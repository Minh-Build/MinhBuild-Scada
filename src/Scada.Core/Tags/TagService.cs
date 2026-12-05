using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Core.Config;
using Scada.Core.Plc;

namespace Scada.Core.Tags;

/// <summary>
/// Đọc tag từ PLC theo chu kỳ, tự kết nối lại khi mất kết nối, ghi nhịp tim (heartbeat) cho PLC.
/// Chạy trên luồng nền; giao diện chỉ đọc kết quả.
/// </summary>
public sealed class TagService : IAsyncDisposable
{
    private readonly IPlc _plc;
    private readonly PlcOptions _options;
    private readonly int _pollIntervalMs;
    private readonly ILogger _log;
    private readonly List<TagState> _tags = [];
    private readonly Dictionary<string, TagState> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ReadBlock> _blocks;
    private readonly PlcAddress? _heartbeat;
    private readonly List<string> _configErrors = [];

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private short _heartbeatValue;
    private long _lastHeartbeatTicks;
    private long _scanCount;
    private string? _lastError;

    public TagService(IPlc plc, IEnumerable<TagDefinition> definitions, PlcOptions options,
        int pollIntervalMs = 200, ILogger<TagService>? log = null)
    {
        _plc = plc;
        _options = options;
        _pollIntervalMs = Math.Max(20, pollIntervalMs);
        _log = (ILogger?)log ?? NullLogger.Instance;

        foreach (var def in definitions)
        {
            if (string.IsNullOrWhiteSpace(def.Name))
            {
                _configErrors.Add($"Tag địa chỉ '{def.Address}' chưa có tên");
                continue;
            }
            if (_byName.ContainsKey(def.Name))
            {
                _configErrors.Add($"Tag '{def.Name}' bị trùng tên");
                continue;
            }
            if (!PlcAddress.TryParse(def.Address, out var address, options.XYOctal))
            {
                _configErrors.Add($"Tag '{def.Name}': địa chỉ '{def.Address}' không hợp lệ");
                continue;
            }
            if (address.IsBitDevice && def.DataType != TagDataType.Bool)
            {
                _configErrors.Add($"Tag '{def.Name}': vùng bit {address} chỉ dùng kiểu Bool");
                continue;
            }

            var state = new TagState(def, address);
            _tags.Add(state);
            _byName[def.Name] = state;
        }

        if (!string.IsNullOrWhiteSpace(options.HeartbeatAddress))
        {
            if (PlcAddress.TryParse(options.HeartbeatAddress, out var hb, options.XYOctal)) _heartbeat = hb;
            else _configErrors.Add($"Địa chỉ heartbeat '{options.HeartbeatAddress}' không hợp lệ");
        }

        _blocks = TagReadPlanner.Plan(_tags);
        foreach (var error in _configErrors) _log.LogWarning("Lỗi cấu hình tag: {Error}", error);
        _log.LogInformation("Đã nạp {Count} tag, {Blocks} khối đọc", _tags.Count, _blocks.Count);
    }

    /// <summary>Có kết quả quét mới (hoặc mất kết nối). Gọi trên luồng nền.</summary>
    public event EventHandler? Updated;

    public IReadOnlyList<TagState> Tags => _tags;
    public IReadOnlyList<string> ConfigErrors => _configErrors;
    public string PlcName => _plc.Name;
    public bool IsConnected => _plc.IsConnected;
    public long ScanCount => Interlocked.Read(ref _scanCount);
    public TimeSpan LastScanTime { get; private set; }
    public string? LastError => _lastError;

    public TagState? Find(string name) => _byName.GetValueOrDefault(name);

    public void Start()
    {
        if (_loop is not null) return;
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_cts is null || _loop is null) return;
        await _cts.CancelAsync().ConfigureAwait(false);
        try { await _loop.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        _loop = null;
        _cts.Dispose();
        _cts = null;
        await _plc.DisconnectAsync().ConfigureAwait(false);
    }

    /// <summary>Ghi giá trị vào tag (đã nhân Scale, Bool: 0/1).</summary>
    public async Task WriteAsync(string tagName, double value, CancellationToken ct = default)
    {
        var tag = Find(tagName) ?? throw new KeyNotFoundException($"Không có tag '{tagName}'");
        if (!tag.Definition.Writable) throw new InvalidOperationException($"Tag '{tagName}' không cho phép ghi");
        if (!_plc.IsConnected) throw new InvalidOperationException("Chưa kết nối PLC");

        if (tag.Address.IsBitDevice)
            await _plc.WriteBitsAsync(tag.Address, [value != 0], ct).ConfigureAwait(false);
        else
            await _plc.WriteWordsAsync(tag.Address, TagCodec.Encode(tag.Definition, value), ct).ConfigureAwait(false);

        _log.LogInformation("Ghi tag {Tag} ({Address}) = {Value}", tag.Definition.Name, tag.Address, value);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        bool connected = false;
        while (!ct.IsCancellationRequested)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                if (!_plc.IsConnected)
                {
                    await _plc.ConnectAsync(ct).ConfigureAwait(false);
                }
                if (!connected)
                {
                    connected = true;
                    _lastError = null;
                    _log.LogInformation("Đã kết nối {Plc}", _plc.Name);
                }

                await ScanAsync(ct).ConfigureAwait(false);
                await HeartbeatAsync(ct).ConfigureAwait(false);

                LastScanTime = sw.Elapsed;
                Interlocked.Increment(ref _scanCount);
                RaiseUpdated();

                int wait = _pollIntervalMs - (int)sw.ElapsedMilliseconds;
                if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                var message = FriendlyMessage(ex);
                if (connected || _lastError != message)
                    _log.LogError("Lỗi truyền thông {Plc}: {Message} ({Detail})", _plc.Name, message, ex.Message);
                _lastError = message;
                connected = false;

                // Ngắt trước, rồi mới báo, để alarm "Mất kết nối PLC" hiện ngay
                try { await _plc.DisconnectAsync().ConfigureAwait(false); } catch { /* bỏ qua */ }
                foreach (var tag in _tags) tag.IsGood = false;
                RaiseUpdated();

                try { await Task.Delay(_options.ReconnectDelayMs, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task ScanAsync(CancellationToken ct)
    {
        var now = DateTime.Now;
        foreach (var block in _blocks)
        {
            if (block.IsBit)
            {
                var bits = await _plc.ReadBitsAsync(block.Start, block.Count, ct).ConfigureAwait(false);
                foreach (var item in block.Items)
                {
                    item.Tag.Value = bits[item.Offset] ? 1 : 0;
                    item.Tag.IsGood = true;
                    item.Tag.Timestamp = now;
                }
            }
            else
            {
                var words = await _plc.ReadWordsAsync(block.Start, block.Count, ct).ConfigureAwait(false);
                foreach (var item in block.Items)
                {
                    int length = item.Tag.Definition.DataType.WordLength();
                    item.Tag.Value = TagCodec.Decode(item.Tag.Definition, words.AsSpan(item.Offset, length));
                    item.Tag.IsGood = true;
                    item.Tag.Timestamp = now;
                }
            }
        }
    }

    private async Task HeartbeatAsync(CancellationToken ct)
    {
        if (_heartbeat is not { } address) return;
        long now = Environment.TickCount64;
        if (now - _lastHeartbeatTicks < _options.HeartbeatIntervalMs) return;
        _lastHeartbeatTicks = now;

        _heartbeatValue = unchecked((short)(_heartbeatValue + 1));
        if (address.IsBitDevice)
            await _plc.WriteBitsAsync(address, [(_heartbeatValue & 1) == 1], ct).ConfigureAwait(false);
        else
            await _plc.WriteWordsAsync(address, [_heartbeatValue], ct).ConfigureAwait(false);
    }

    /// <summary>Thông báo lỗi dễ hiểu cho người vận hành.</summary>
    internal static string FriendlyMessage(Exception ex) => ex switch
    {
        TimeoutException => ex.Message,
        EndOfStreamException => "PLC đã đóng kết nối",
        System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.ConnectionRefused } =>
            "PLC từ chối kết nối (sai IP/port hoặc port chưa mở)",
        IOException or System.Net.Sockets.SocketException => "Mất kết nối mạng với PLC",
        _ => ex.Message,
    };

    private void RaiseUpdated()
    {
        try { Updated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { _log.LogError(ex, "Lỗi khi xử lý dữ liệu tag"); }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await _plc.DisposeAsync().ConfigureAwait(false);
    }
}
