using Scada.Core.Tags;

namespace Scada.Core.Alarms;

/// <summary>Một lần xảy ra alarm.</summary>
public sealed class AlarmRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string TagName { get; init; } = "";
    public string Text { get; init; } = "";
    public AlarmSeverity Severity { get; init; }
    public DateTime TimeOn { get; init; }
    public DateTime? TimeOff { get; set; }
    public DateTime? AckTime { get; set; }

    public bool IsActive => TimeOff is null;
    public bool IsAcked => AckTime is not null;

    public AlarmRecord Clone() => (AlarmRecord)MemberwiseClone();
}
