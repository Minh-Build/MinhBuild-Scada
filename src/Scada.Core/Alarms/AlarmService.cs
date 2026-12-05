using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Core.History;
using Scada.Core.Tags;

namespace Scada.Core.Alarms;

/// <summary>
/// Theo dõi tag alarm. Alarm ở trong danh sách hiện tại cho đến khi đã hết lỗi VÀ đã được xác nhận.
/// Mất kết nối PLC cũng là một alarm.
/// </summary>
public sealed class AlarmService
{
    public const string PlcConnectionKey = "__PLC_CONNECTION__";

    private readonly TagService _tags;
    private readonly IHistoryStore? _store;
    private readonly ILogger _log;
    private readonly object _lock = new();
    private readonly Dictionary<string, AlarmRecord> _current = new(StringComparer.OrdinalIgnoreCase);
    private bool _hasScanned;

    public AlarmService(TagService tags, IHistoryStore? store = null, ILogger<AlarmService>? log = null)
    {
        _tags = tags;
        _store = store;
        _log = (ILogger?)log ?? NullLogger.Instance;
        _tags.Updated += (_, _) => Evaluate();
    }

    /// <summary>Danh sách alarm thay đổi. Gọi trên luồng nền.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<AlarmRecord> GetCurrent()
    {
        lock (_lock)
        {
            return _current.Values.Select(a => a.Clone()).OrderByDescending(a => a.TimeOn).ToList();
        }
    }

    public int ActiveCount
    {
        get { lock (_lock) return _current.Values.Count(a => a.IsActive); }
    }

    /// <summary>Kiểm tra lại toàn bộ tag alarm (TagService tự gọi sau mỗi chu kỳ quét).</summary>
    public void Evaluate()
    {
        var changed = new List<AlarmRecord>();
        var now = DateTime.Now;

        lock (_lock)
        {
            if (_tags.IsConnected) _hasScanned = true;
            // Chỉ báo mất kết nối sau khi đã từng kết nối, hoặc khi đã có lỗi kết nối
            bool plcLost = !_tags.IsConnected && (_hasScanned || _tags.LastError is not null);
            Set(PlcConnectionKey, plcLost, $"Mất kết nối PLC ({_tags.PlcName})", AlarmSeverity.Error, now, changed);

            foreach (var tag in _tags.Tags)
            {
                if (!tag.Definition.IsAlarm || !tag.IsGood) continue;
                Set(tag.Definition.Name, tag.Value != 0, tag.Definition.DisplayName, tag.Definition.AlarmSeverity, now, changed);
            }
        }

        Publish(changed);
    }

    public void Acknowledge(Guid id) => Acknowledge(a => a.Id == id);

    public void AcknowledgeAll() => Acknowledge(_ => true);

    private void Acknowledge(Func<AlarmRecord, bool> match)
    {
        var changed = new List<AlarmRecord>();
        var now = DateTime.Now;
        lock (_lock)
        {
            foreach (var (key, alarm) in _current.ToList())
            {
                if (alarm.IsAcked || !match(alarm)) continue;
                alarm.AckTime = now;
                changed.Add(alarm.Clone());
                if (!alarm.IsActive) _current.Remove(key);
            }
        }
        if (changed.Count > 0) _log.LogInformation("Đã xác nhận {Count} alarm", changed.Count);
        Publish(changed);
    }

    private void Set(string key, bool on, string text, AlarmSeverity severity, DateTime now, List<AlarmRecord> changed)
    {
        _current.TryGetValue(key, out var existing);

        if (on)
        {
            if (existing is { IsActive: true }) return;
            var alarm = new AlarmRecord { TagName = key, Text = text, Severity = severity, TimeOn = now };
            _current[key] = alarm;
            changed.Add(alarm.Clone());
            _log.LogWarning("ALARM ON: {Text}", text);
        }
        else if (existing is { IsActive: true })
        {
            existing.TimeOff = now;
            changed.Add(existing.Clone());
            if (existing.IsAcked) _current.Remove(key);
            _log.LogInformation("ALARM OFF: {Text}", existing.Text);
        }
    }

    private void Publish(List<AlarmRecord> changed)
    {
        if (changed.Count == 0) return;

        if (_store is not null)
        {
            foreach (var alarm in changed) _ = SaveAsync(alarm);
        }

        try { Changed?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { _log.LogError(ex, "Lỗi xử lý sự kiện alarm"); }
    }

    private async Task SaveAsync(AlarmRecord alarm)
    {
        try { await _store!.SaveAlarmAsync(alarm).ConfigureAwait(false); }
        catch (Exception ex) { _log.LogError(ex, "Lỗi lưu alarm vào cơ sở dữ liệu"); }
    }
}
