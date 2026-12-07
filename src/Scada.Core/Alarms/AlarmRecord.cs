using Scada.Core.Tags;

namespace Scada.Core.Alarms;

/// <summary>Một lần xảy ra alarm.</summary>
public sealed class AlarmRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Khóa alarm: "PLC1/A5" (alarm số 5) hoặc "PLC1/CONN" (mất kết nối).</summary>
    public string TagName { get; init; } = "";

    /// <summary>Tên PLC phát sinh alarm.</summary>
    public string Source { get; init; } = "";
    public string Text { get; init; } = "";
    public AlarmSeverity Severity { get; init; }
    public DateTime TimeOn { get; init; }
    public DateTime? TimeOff { get; set; }
    public DateTime? AckTime { get; set; }
    public string AckUser { get; set; } = "";

    public bool IsActive => TimeOff is null;
    public bool IsAcked => AckTime is not null;

    public AlarmRecord Clone() => (AlarmRecord)MemberwiseClone();
}
