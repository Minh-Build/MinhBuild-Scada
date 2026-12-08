using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Core.Devices;
using Scada.Core.History;
using Scada.Core.Tags;

namespace Scada.Core.Alarms;

/// <summary>
/// Theo dõi alarm của mọi PLC (dải Alarm + mất kết nối).
/// Alarm ở trong danh sách hiện tại cho đến khi đã hết lỗi VÀ đã được xác nhận.
/// </summary>
public sealed class AlarmService
{
    private DeviceManager _devices;
    private readonly IHistoryStore? _store;
    private readonly ILogger _log;
    private readonly object _lock = new();
    private readonly Dictionary<string, AlarmRecord> _current = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _aliveSince = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Alarm mất kết nối chỉ tắt khi đã kết nối lại liên tục trong khoảng này,
    /// để mạng chập chờn không sinh hàng loạt alarm.
    /// </summary>
    public TimeSpan ConnectionClearDelay { get; set; } = TimeSpan.FromSeconds(10);

    public AlarmService(DeviceManager devices, IHistoryStore? store = null, ILogger<AlarmService>? log = null)
    {
        _devices = devices;
        _store = store;
        _log = (ILogger?)log ?? NullLogger.Instance;
        _devices.Updated += OnDeviceUpdated;
    }

    /// <summary>Chuyển sang bộ PLC mới sau khi đổi cấu hình; giữ nguyên alarm đang có.</summary>
    public void Attach(DeviceManager devices)
    {
        _devices.Updated -= OnDeviceUpdated;
        _devices = devices;
        _devices.Updated += OnDeviceUpdated;
        RemoveMissing();
    }

    private void OnDeviceUpdated(object? sender, EventArgs e)
    {
        if (sender is DeviceService d) Evaluate(d);
    }

    /// <summary>Danh sách alarm thay đổi. Gọi trên luồng nền.</summary>
    public event EventHandler? Changed;

    public static string ConnectionKey(DeviceService d) => $"{d.Id}/CONN";
    public static string SystemKey(DeviceService d, string code) => SystemAlarms.Key(d.Id, code);

    /// <summary>Phản hồi chậm: thời gian đọc vượt 3 lần chu kỳ (tối thiểu 300 ms) liên tục quá khoảng này.</summary>
    public TimeSpan SlowDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Alarm "Ghi xuống PLC thất bại" tự hết sau khoảng này nếu không lỗi thêm.</summary>
    public TimeSpan WriteFailHold { get; set; } = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, DateTime> _slowSince = new(StringComparer.OrdinalIgnoreCase);
    public static string AlarmKey(DeviceService d, int no) => $"{d.Id}/A{no}";
    public static string WarningKey(DeviceService d) => $"{d.Id}/COMWARN";

    public IReadOnlyList<AlarmRecord> GetCurrent()
    {
        lock (_lock)
            return _current.Values.Select(a => a.Clone()).OrderByDescending(a => a.TimeOn).ToList();
    }

    public int ActiveCount
    {
        get { lock (_lock) return _current.Values.Count(a => a.IsActive); }
    }

    /// <summary>Kiểm tra lại alarm của một PLC (tự gọi sau mỗi lần đọc).</summary>
    public void Evaluate(DeviceService device)
    {
        var changed = new List<AlarmRecord>();
        var now = DateTime.Now;
        lock (_lock)
        {
            // SYS-01 mất kết nối mạng / SYS-02 vẫn kết nối nhưng heartbeat PLC đứng (STOP, treo)
            bool everTried = device.HasConnectedOnce || device.LastError is not null;
            bool stopped = device.IsConnected && !device.IsAlive;
            bool lost = !device.IsConnected && everTried;
            SetWithClearDelay(device, SystemAlarms.ConnLost, lost, null, now, changed);
            SetWithClearDelay(device, SystemAlarms.PlcStopped, stopped, null, now, changed);

            var warning = device.IsConnected ? device.Warning : null;
            SetSys(device, SystemAlarms.CommError, warning is not null, "Lỗi truyền thông: " + (warning ?? ""), now, changed);

            // SYS-04 phản hồi chậm
            string slowKey = SystemKey(device, SystemAlarms.SlowResponse);
            bool slowNow = device.IsAlive && device.Ranges.Values.Any(r => r.IsGood && r.LastReadMs > Math.Max(3.0 * r.IntervalMs, 300));
            if (slowNow)
            {
                if (!_slowSince.TryGetValue(slowKey, out var since)) _slowSince[slowKey] = since = now;
                if (now - since >= SlowDelay) SetSys(device, SystemAlarms.SlowResponse, true, null, now, changed);
            }
            else
            {
                _slowSince.Remove(slowKey);
                SetSys(device, SystemAlarms.SlowResponse, false, null, now, changed);
            }

            // SYS-05 ghi thất bại gần đây, SYS-06 sai cấu hình
            bool writeFail = device.LastWriteFailTime is { } wf && now - wf < WriteFailHold;
            SetSys(device, SystemAlarms.WriteFailed, writeFail,
                "Ghi xuống PLC thất bại: " + (device.LastWriteError ?? ""), now, changed);
            SetSys(device, SystemAlarms.ConfigError, device.ConfigErrors.Count > 0,
                "Sai cấu hình trạm: " + string.Join("; ", device.ConfigErrors.Take(2)), now, changed);

            foreach (var def in device.Config.Alarms)
            {
                if (device.GetAlarmBit(def.No) is not { } on) continue; // chưa đọc được
                Set(AlarmKey(device, def.No), device.Name, on, def.Text, def.Severity, now, changed);
            }
        }
        Publish(changed);
    }

    public void Acknowledge(Guid id, string user) => Acknowledge(a => a.Id == id, user);

    public void AcknowledgeAll(string user) => Acknowledge(_ => true, user);

    private void Acknowledge(Func<AlarmRecord, bool> match, string user)
    {
        var changed = new List<AlarmRecord>();
        var now = DateTime.Now;
        lock (_lock)
        {
            foreach (var (key, alarm) in _current.ToList())
            {
                if (alarm.IsAcked || !match(alarm)) continue;
                alarm.AckTime = now;
                alarm.AckUser = user;
                changed.Add(alarm.Clone());
                if (!alarm.IsActive) _current.Remove(key);
            }
        }
        // Mức Debug: đã có trong Nhật ký thao tác, không lặp trên trang Log
        if (changed.Count > 0) _log.LogDebug("{User} xác nhận {Count} alarm", user, changed.Count);
        Publish(changed);
    }

    private void SetSys(DeviceService d, string code, bool on, string? text, DateTime now, List<AlarmRecord> changed)
    {
        var def = SystemAlarms.Find(code)!;
        Set(SystemKey(d, code), d.Name, on, text ?? def.Text, def.Severity, now, changed);
    }

    /// <summary>Bật ngay; chỉ tắt khi đã bình thường liên tục ConnectionClearDelay (tránh mạng chập chờn sinh nhiều alarm).</summary>
    private void SetWithClearDelay(DeviceService d, string code, bool on, string? text, DateTime now, List<AlarmRecord> changed)
    {
        string key = SystemKey(d, code);
        if (on)
        {
            _aliveSince.Remove(key);
            SetSys(d, code, true, text, now, changed);
        }
        else if (_current.TryGetValue(key, out var a) && a.IsActive)
        {
            if (!_aliveSince.TryGetValue(key, out var since)) _aliveSince[key] = since = now;
            if (now - since >= ConnectionClearDelay)
            {
                _aliveSince.Remove(key);
                SetSys(d, code, false, text, now, changed);
            }
        }
    }

    /// <summary>
    /// Alarm hệ thống của máy tính SCADA (PC-xx), do bộ giám sát máy tính gọi.
    /// pulse = true: sự kiện một lần (bật rồi tắt ngay, nằm trong danh sách đến khi xác nhận).
    /// </summary>
    public void SetPc(string code, bool on, string? text = null, bool pulse = false)
    {
        var def = SystemAlarms.Find(code) ?? throw new ArgumentException($"Không có mã {code}", nameof(code));
        var changed = new List<AlarmRecord>();
        var now = DateTime.Now;
        string key = SystemAlarms.Key(SystemAlarms.PcScope, code);
        lock (_lock)
        {
            Set(key, SystemAlarms.PcSourceName, on, text ?? def.Text, def.Severity, now, changed);
            if (on && pulse) Set(key, SystemAlarms.PcSourceName, false, "", def.Severity, now, changed);
        }
        Publish(changed);
    }

    /// <summary>Bỏ alarm của PLC không còn trong cấu hình (sau khi đổi cấu hình).</summary>
    public void RemoveMissing()
    {
        lock (_lock)
        {
            var valid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in _devices.Devices)
            {
                foreach (var sys in SystemAlarms.For(SystemAlarmScope.Station)) valid.Add(SystemKey(d, sys.Code));
                foreach (var a in d.Config.Alarms) valid.Add(AlarmKey(d, a.No));
            }
            foreach (var key in _current.Keys.Where(k => !valid.Contains(k) && !k.StartsWith(SystemAlarms.PcScope + "/", StringComparison.OrdinalIgnoreCase)).ToList())
                _current.Remove(key);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Set(string key, string source, bool on, string text, AlarmSeverity severity, DateTime now, List<AlarmRecord> changed)
    {
        _current.TryGetValue(key, out var existing);
        if (on)
        {
            if (existing is { IsActive: true }) return;
            var alarm = new AlarmRecord { TagName = key, Source = source, Text = text, Severity = severity, TimeOn = now };
            _current[key] = alarm;
            changed.Add(alarm.Clone());
            _log.LogWarning("ALARM ON [{Source}]: {Text}", source, text);
        }
        else if (existing is { IsActive: true })
        {
            existing.TimeOff = now;
            changed.Add(existing.Clone());
            if (existing.IsAcked) _current.Remove(key);
            _log.LogInformation("ALARM OFF [{Source}]: {Text}", source, existing.Text);
        }
    }

    private void Publish(List<AlarmRecord> changed)
    {
        if (changed.Count == 0) return;
        if (_store is not null)
            foreach (var alarm in changed) _ = SaveAsync(alarm);
        try { Changed?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { _log.LogError(ex, "Lỗi xử lý sự kiện alarm"); }
    }

    private async Task SaveAsync(AlarmRecord alarm)
    {
        try { await _store!.SaveAlarmAsync(alarm).ConfigureAwait(false); }
        catch (Exception ex) { _log.LogError(ex, "Lỗi lưu alarm vào cơ sở dữ liệu"); }
    }
}
