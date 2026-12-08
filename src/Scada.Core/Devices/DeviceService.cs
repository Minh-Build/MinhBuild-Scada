using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Core.Devices;

/// <summary>Trạng thái đọc của một dải.</summary>
public sealed class RangeState
{
    internal RangeState(RangeKind kind, PlcAddress start, int length, int intervalMs)
    {
        Kind = kind;
        Start = start;
        Length = length;
        IntervalMs = intervalMs;
        WordCount = RangeMath.WordCount(kind, length);
        Words = new short[WordCount];
    }

    public RangeKind Kind { get; }
    public PlcAddress Start { get; }
    public int Length { get; }
    public int IntervalMs { get; }
    public int WordCount { get; }
    public string EndAddress => RangeMath.EndAddress(Kind, Start, Length);

    /// <summary>Dữ liệu thô vừa đọc (dải bit: 16 bit/word, bit 0 = thiết bị đầu).</summary>
    internal short[] Words { get; }

    public bool IsGood { get; internal set; }

    /// <summary>Lỗi PLC trả về khi đọc dải này (kết nối vẫn tốt). Null = không lỗi.</summary>
    public string? Error { get; internal set; }
    public double LastReadMs { get; internal set; }
    public DateTime LastReadTime { get; internal set; }
    public long ReadCount { get; internal set; }
    internal long NextDueTicks { get; set; }

    public bool GetBit(int index) =>
        index >= 0 && index < Length && (Words[index / 16] & (1 << (index % 16))) != 0;

    /// <summary>Word thứ index của dải (dải Word). Ngoài dải trả 0.</summary>
    public short GetWord(int index) => index >= 0 && index < WordCount ? Words[index] : (short)0;
}

/// <summary>
/// Truyền thông với 1 PLC: đọc từng dải theo chu kỳ riêng (dải nhanh đọc nhiều lần, dải chậm đọc ít),
/// ghi tag, heartbeat, tự kết nối lại. Mỗi dải là 1 lần đọc liên tục (chia nhỏ nếu &gt; 960 word).
/// </summary>
public sealed class DeviceService : IAsyncDisposable
{
    public const int MaxWordsPerRequest = 960;

    private readonly IPlc _plc;
    private readonly ILogger _log;
    private readonly List<TagState> _tags = [];
    private readonly Dictionary<string, TagState> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<RangeKind, RangeState> _ranges = new();
    private readonly Dictionary<RangeKind, List<(TagState Tag, int Offset)>> _tagsByRange = new();
    private readonly List<string> _configErrors = [];
    private readonly PlcAddress? _heartbeat;

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private short _heartbeatValue;
    private long _lastHeartbeatTicks;
    private volatile string? _lastError;
    private volatile string? _heartbeatError;

    // Heartbeat PLC → PC
    private readonly int _plcBeatOffset = -1;
    private bool _beatInit;
    private short _lastBeatValue;
    private long _lastBeatTicks;
    private long _beatCount;
    private DateTime _lastBeatTime;
    private DateTime _lastAliveTime;

    public DeviceService(DeviceConfig config, IPlc plc, ILogger<DeviceService>? log = null)
    {
        Config = config;
        _plc = plc;
        _log = (ILogger?)log ?? NullLogger.Instance;

        foreach (var kind in Enum.GetValues<RangeKind>())
        {
            var r = config.GetRange(kind);
            if (!PlcAddress.TryParse(r.Start, out var start))
            {
                _configErrors.Add($"Dải {RangeMath.KindName(kind)}: địa chỉ '{r.Start}' không hợp lệ");
                continue;
            }
            _ranges[kind] = new RangeState(kind, start, Math.Max(0, r.Length), Math.Max(50, r.IntervalMs));
            _tagsByRange[kind] = [];
        }

        foreach (var def in config.Tags)
        {
            if (string.IsNullOrWhiteSpace(def.Name) || _byName.ContainsKey(def.Name)) continue;
            if (!_ranges.TryGetValue(def.Range, out var range) || def.Range == RangeKind.Alarm) continue;
            if (def.Offset < 0 || def.Offset + def.Length > range.Length) continue;
            var state = new TagState(def, RangeMath.TagAddress(range.Start, def));
            _tags.Add(state);
            _byName[def.Name] = state;
            _tagsByRange[def.Range].Add((state, def.Offset));
        }

        if (config.HeartbeatOffset >= 0 && _ranges.TryGetValue(RangeKind.WriteWord, out var ww)
            && config.HeartbeatOffset < ww.Length)
            _heartbeat = ww.Start.Offset(config.HeartbeatOffset);

        if (config.PlcHeartbeatOffset >= 0 && _ranges.TryGetValue(RangeKind.ReadWord, out var rw)
            && config.PlcHeartbeatOffset < rw.Length)
            _plcBeatOffset = config.PlcHeartbeatOffset;

        int skipped = config.Tags.Count - _tags.Count;
        if (skipped > 0) _configErrors.Add($"{skipped} tag cấu hình sai đã bị bỏ qua");
        foreach (var e in _configErrors) _log.LogWarning("[{Plc}] {Error}", config.Name, e);
    }

    /// <summary>Có dữ liệu mới hoặc thay đổi kết nối. Gọi trên luồng nền.</summary>
    public event EventHandler? Updated;

    public DeviceConfig Config { get; }
    public string Id => Config.Id;
    public string Name => Config.Name;
    public string PlcName => _plc.Name;
    public bool IsConnected => _plc.IsConnected;

    /// <summary>Có dùng heartbeat PLC → PC (word PLC tự tăng) để xác định kết nối.</summary>
    public bool UsesPlcHeartbeat => _plcBeatOffset >= 0;

    /// <summary>
    /// Kết nối thật sự còn sống: mạng thông VÀ (nếu dùng) heartbeat PLC vẫn thay đổi trong thời gian chờ.
    /// PLC STOP / chương trình treo → heartbeat đứng → IsAlive = false dù mạng vẫn thông.
    /// </summary>
    public bool IsAlive => _plc.IsConnected
        && (!UsesPlcHeartbeat || Environment.TickCount64 - Interlocked.Read(ref _lastBeatTicks) <= Config.PlcHeartbeatTimeoutMs);

    /// <summary>Số lần heartbeat PLC đã thay đổi (giao diện nháy chấm xanh mỗi lần tăng).</summary>
    public long BeatCount => Interlocked.Read(ref _beatCount);

    /// <summary>Lần cuối heartbeat PLC thay đổi.</summary>
    public DateTime LastBeatTime => _lastBeatTime;

    /// <summary>Lần cuối đọc được dữ liệu khi kết nối còn sống ("số liệu lúc ...").</summary>
    public DateTime LastAliveTime => _lastAliveTime;

    /// <summary>Lý do mất kết nối để hiển thị. Null = đang sống.</summary>
    public string? LostReason => IsAlive ? null
        : _plc.IsConnected ? "PLC không gửi heartbeat (PLC STOP hoặc chương trình dừng)"
        : LastError ?? "Đang kết nối...";
    public string? LastError => _lastError;

    /// <summary>Lần ghi xuống PLC thất bại gần nhất (alarm SYS-05). Ghi thành công sau đó thì xóa.</summary>
    public DateTime? LastWriteFailTime { get; private set; }
    public string? LastWriteError { get; private set; }

    private async Task GuardWriteAsync(Func<Task> write)
    {
        try
        {
            await write().ConfigureAwait(false);
            LastWriteFailTime = null;
            LastWriteError = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastWriteFailTime = DateTime.Now;
            LastWriteError = ex.Message;
            Updated?.Invoke(this, EventArgs.Empty);
            throw;
        }
    }
    public bool HasConnectedOnce { get; private set; }

    /// <summary>Cảnh báo khi vẫn kết nối nhưng PLC báo lỗi (dải đọc lỗi, heartbeat bị từ chối...). Null = bình thường.</summary>
    public string? Warning =>
        _heartbeatError is { } hb ? $"Heartbeat: {hb}"
        : _ranges.Values.FirstOrDefault(r => r.Error is not null) is { } r ? $"Dải {RangeMath.KindName(r.Kind)}: {r.Error}"
        : null;
    public IReadOnlyList<TagState> Tags => _tags;
    public IReadOnlyList<string> ConfigErrors => _configErrors;
    public IReadOnlyDictionary<RangeKind, RangeState> Ranges => _ranges;

    public TagState? Find(string name) => _byName.GetValueOrDefault(name);
    public IEnumerable<TagState> TagsIn(RangeKind kind) =>
        _tagsByRange.TryGetValue(kind, out var list) ? list.Select(x => x.Tag) : [];

    /// <summary>Alarm số no đang bật? Null nếu chưa đọc được.</summary>
    public bool? GetAlarmBit(int no) =>
        _ranges.TryGetValue(RangeKind.Alarm, out var r) && r.IsGood && no < r.Length ? r.GetBit(no) : null;

    public void Start()
    {
        if (_loop is not null || !Config.Enabled) return;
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
        try { await _plc.DisconnectAsync().ConfigureAwait(false); } catch { /* bỏ qua */ }
    }

    /// <summary>Ghi giá trị vào tag thuộc dải Ghi (đã nhân Scale; Bool: 0/1). Kiểm tra Min/Max.</summary>
    public async Task WriteAsync(string tagName, double value, CancellationToken ct = default)
    {
        var tag = Find(tagName) ?? throw new KeyNotFoundException($"Không có tag '{tagName}'");
        var def = tag.Definition;
        if (!def.IsWritable) throw new InvalidOperationException($"Tag '{tagName}' nằm trong dải đọc, không ghi được");
        if (!_plc.IsConnected) throw new InvalidOperationException("Chưa kết nối PLC");
        if (def.Min is { } min && value < min) throw new ArgumentOutOfRangeException(nameof(value), $"Giá trị nhỏ hơn Min ({min})");
        if (def.Max is { } max && value > max) throw new ArgumentOutOfRangeException(nameof(value), $"Giá trị lớn hơn Max ({max})");

        var range = _ranges[def.Range];
        var address = range.Start.Offset(def.Offset);
        if (def.IsBitRange)
            await GuardWriteAsync(() => _plc.WriteBitsAsync(address, [value != 0], ct)).ConfigureAwait(false);
        else
            await GuardWriteAsync(() => _plc.WriteWordsAsync(address, TagCodec.Encode(def, value), ct)).ConfigureAwait(false);

        range.NextDueTicks = 0; // đọc lại ngay để hiển thị giá trị PLC đã nhận
        _log.LogInformation("[{Plc}] Ghi {Tag} ({Address}) = {Value}", Name, def.Name, address, value);
    }

    /// <summary>
    /// Ghi trực tiếp 1 bit / 1 word theo vị trí trong dải Ghi Bit / Ghi Word (khu INTERFACE).
    /// Không cần khai báo tag. Kiểm tra quyền do giao diện làm.
    /// </summary>
    public async Task WriteRawAsync(RangeKind kind, int offset, int value, CancellationToken ct = default)
    {
        if (kind is not (RangeKind.WriteBit or RangeKind.WriteWord))
            throw new InvalidOperationException("Chỉ được ghi vào dải Ghi Bit / Ghi Word");
        if (!_ranges.TryGetValue(kind, out var range) || offset < 0 || offset >= range.Length)
            throw new ArgumentOutOfRangeException(nameof(offset), "Vị trí nằm ngoài dải");
        if (!_plc.IsConnected) throw new InvalidOperationException("Chưa kết nối PLC");
        if (kind == RangeKind.WriteWord && value is < short.MinValue or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "Giá trị vượt 16 bit");

        var address = range.Start.Offset(offset);
        if (kind == RangeKind.WriteBit)
            await GuardWriteAsync(() => _plc.WriteBitsAsync(address, [value != 0], ct)).ConfigureAwait(false);
        else
            await GuardWriteAsync(() => _plc.WriteWordsAsync(address, [unchecked((short)value)], ct)).ConfigureAwait(false);
        range.NextDueTicks = 0;
        _log.LogInformation("[{Plc}] Ghi trực tiếp {Address} = {Value}", Name, address, value);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        bool connected = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!_plc.IsConnected) await _plc.ConnectAsync(ct).ConfigureAwait(false);
                if (!connected)
                {
                    connected = true;
                    HasConnectedOnce = true;
                    _lastError = null;
                    foreach (var r in _ranges.Values) r.NextDueTicks = 0;
                    _beatInit = false;
                    Interlocked.Exchange(ref _lastBeatTicks, Environment.TickCount64); // cho PLC thời gian gửi heartbeat đầu
                    _log.LogInformation("[{Plc}] Đã kết nối {Name}", Name, _plc.Name);
                }

                bool anyRead = false;
                long now = Environment.TickCount64;
                // Alarm và dải bit thường cần nhanh → đọc trước
                foreach (var range in _ranges.Values.OrderBy(r => r.IntervalMs))
                {
                    if (range.Length == 0 || now < range.NextDueTicks) continue;
                    try
                    {
                        await ReadRangeAsync(range, ct).ConfigureAwait(false);
                        range.Error = null;
                    }
                    catch (PlcResponseException ex)
                    {
                        // PLC trả lời nhưng báo lỗi: giữ kết nối, chỉ đánh dấu dải này lỗi
                        if (range.Error != ex.Message)
                            _log.LogWarning("[{Plc}] Dải {Range} ({Start}): {Message}", Name, RangeMath.KindName(range.Kind), range.Start, ex.Message);
                        range.Error = ex.Message;
                        range.IsGood = false;
                        if (_tagsByRange.TryGetValue(range.Kind, out var bad))
                            foreach (var (tag, _) in bad) tag.IsGood = false;
                    }
                    range.NextDueTicks = Environment.TickCount64 + range.IntervalMs;
                    anyRead = true;
                }
                await HeartbeatAsync(ct).ConfigureAwait(false);
                if (anyRead) RaiseUpdated();

                long nextDue = _ranges.Values.Where(r => r.Length > 0).Select(r => r.NextDueTicks).DefaultIfEmpty(now + 100).Min();
                int wait = (int)Math.Clamp(nextDue - Environment.TickCount64, 5, 100);
                await Task.Delay(wait, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                var message = FriendlyMessage(ex);
                if (connected || _lastError != message)
                {
                    // Chỉ thêm chi tiết gốc khi khác câu thông báo (tránh lặp chữ)
                    if (string.Equals(message, ex.Message, StringComparison.Ordinal))
                        _log.LogError("[{Plc}] Lỗi truyền thông: {Message}", Name, message);
                    else
                        _log.LogError("[{Plc}] Lỗi truyền thông: {Message} ({Detail})", Name, message, ex.Message);
                }
                _lastError = message;
                connected = false;

                // Ngắt trước rồi mới báo, để alarm "Mất kết nối PLC" hiện ngay
                try { await _plc.DisconnectAsync().ConfigureAwait(false); } catch { /* bỏ qua */ }
                foreach (var tag in _tags) tag.IsGood = false;
                foreach (var r in _ranges.Values) r.IsGood = false;
                RaiseUpdated();

                try { await Task.Delay(Math.Max(200, Config.ReconnectDelayMs), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task ReadRangeAsync(RangeState range, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        for (int done = 0; done < range.WordCount; done += MaxWordsPerRequest)
        {
            int count = Math.Min(MaxWordsPerRequest, range.WordCount - done);
            // Dải bit đọc theo đơn vị word (16 bit/word) để giảm dữ liệu truyền
            var start = range.Start.Offset(range.Start.IsBitDevice ? done * 16 : done);
            var words = await _plc.ReadWordsAsync(start, count, ct).ConfigureAwait(false);
            Array.Copy(words, 0, range.Words, done, count);
        }
        range.LastReadMs = sw.Elapsed.TotalMilliseconds;
        range.LastReadTime = DateTime.Now;
        range.ReadCount++;
        range.IsGood = true;

        if (range.Kind == RangeKind.ReadWord && _plcBeatOffset >= 0) CheckPlcHeartbeat(range.Words[_plcBeatOffset], range.LastReadTime);
        if (IsAlive) _lastAliveTime = range.LastReadTime;

        if (!_tagsByRange.TryGetValue(range.Kind, out var list)) return;
        var now = range.LastReadTime;
        bool bitRange = RangeMath.IsBitRange(range.Kind);
        foreach (var (tag, offset) in list)
        {
            if (tag.Definition.DataType == TagDataType.String)
                tag.Text = TagCodec.DecodeString(range.Words.AsSpan(offset, tag.Definition.Length));
            tag.Value = bitRange
                ? (range.GetBit(offset) ? 1 : 0)
                : TagCodec.Decode(tag.Definition, range.Words.AsSpan(offset, tag.Definition.Length));
            tag.IsGood = true;
            tag.Timestamp = now;
        }
    }

    private void CheckPlcHeartbeat(short value, DateTime now)
    {
        if (_beatInit && value == _lastBeatValue) return;
        bool first = !_beatInit;
        _beatInit = true;
        _lastBeatValue = value;
        if (first) return; // giá trị đầu tiên chưa chứng minh PLC đang chạy
        Interlocked.Exchange(ref _lastBeatTicks, Environment.TickCount64);
        Interlocked.Increment(ref _beatCount);
        _lastBeatTime = now;
    }

    private async Task HeartbeatAsync(CancellationToken ct)
    {
        if (_heartbeat is not { } address) return;
        long now = Environment.TickCount64;
        if (now - _lastHeartbeatTicks < Config.HeartbeatIntervalMs) return;
        _lastHeartbeatTicks = now;
        // Heartbeat PC → PLC chỉ đảo 0 ↔ 1 mỗi chu kỳ (không tăng dần, không tràn). PLC chỉ cần thấy giá trị thay đổi.
        _heartbeatValue = (short)(_heartbeatValue == 0 ? 1 : 0);
        try
        {
            await _plc.WriteWordsAsync(address, [_heartbeatValue], ct).ConfigureAwait(false);
            _heartbeatError = null;
        }
        catch (PlcResponseException ex)
        {
            if (_heartbeatError != ex.Message)
                _log.LogWarning("[{Plc}] Không ghi được heartbeat {Address}: {Message}", Name, address, ex.Message);
            _heartbeatError = ex.Message;
        }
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
        catch (Exception ex) { _log.LogError(ex, "Lỗi khi xử lý dữ liệu PLC"); }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await _plc.DisposeAsync().ConfigureAwait(false);
    }
}
