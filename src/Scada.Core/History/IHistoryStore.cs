using Scada.Core.Alarms;

namespace Scada.Core.History;

public sealed record TagLogRow(DateTime Time, string TagName, double Value);

/// <summary>Lưu trữ lịch sử (alarm, giá trị tag). Cài đặt cụ thể: SQLite trong Scada.Data.</summary>
public interface IHistoryStore
{
    Task InitializeAsync();
    Task SaveAlarmAsync(AlarmRecord alarm);
    Task SaveTagSnapshotAsync(DateTime time, IReadOnlyList<(string TagName, double Value)> values);
    Task<IReadOnlyList<AlarmRecord>> GetAlarmsAsync(DateTime from, DateTime to);
    Task<IReadOnlyList<TagLogRow>> GetTagLogAsync(DateTime from, DateTime to);
    Task DeleteOlderThanAsync(DateTime time);
}
