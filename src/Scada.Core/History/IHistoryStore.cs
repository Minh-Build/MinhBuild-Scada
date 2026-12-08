using Scada.Core.Alarms;

namespace Scada.Core.History;

public sealed record TagLogRow(DateTime Time, string TagName, double Value);

/// <summary>Một dòng nhật ký thao tác: ai làm gì, lúc nào.</summary>
public sealed record AuditEntry(DateTime Time, string User, string Level, string Action, string Detail);

/// <summary>Lưu trữ lịch sử (alarm, giá trị tag, nhật ký thao tác). Cài đặt: SQLite trong Scada.Data.</summary>
public interface IHistoryStore
{
    Task InitializeAsync();
    Task SaveAlarmAsync(AlarmRecord alarm);
    Task SaveTagSnapshotAsync(DateTime time, IReadOnlyList<(string TagName, double Value)> values);
    Task SaveAuditAsync(AuditEntry entry);
    Task<IReadOnlyList<AlarmRecord>> GetAlarmsAsync(DateTime from, DateTime to);
    Task<IReadOnlyList<TagLogRow>> GetTagLogAsync(DateTime from, DateTime to);
    Task<IReadOnlyList<AuditEntry>> GetAuditAsync(DateTime from, DateTime to);
    Task DeleteOlderThanAsync(DateTime time);

    /// <summary>
    /// Đóng các alarm chưa có thời gian kết thúc (SCADA tắt hoặc mất điện khi alarm đang xảy ra).
    /// Trả về số alarm đã đóng.
    /// </summary>
    Task<int> CloseOpenAlarmsAsync(DateTime time);
}
