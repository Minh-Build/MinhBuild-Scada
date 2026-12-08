using Scada.Core.Devices;
using Scada.Core.Tags;

namespace Scada.Core.Alarms;

/// <summary>Alarm hệ thống: SYS = theo từng trạm PLC, PC = máy tính SCADA.</summary>
public enum SystemAlarmScope { Station, Pc }

/// <summary>Một alarm hệ thống cố định: mã, nội dung, mức độ không đổi được; hướng dẫn mặc định sửa được.</summary>
public sealed record SystemAlarmDef(string Code, string Text, AlarmSeverity Severity, SystemAlarmScope Scope,
    string[] Causes, string[] Steps);

/// <summary>Danh mục alarm hệ thống (mã cố định, bản duyệt v0.8).</summary>
public static class SystemAlarms
{
    /// <summary>Mã "trạm" của nhóm PC (không thuộc trạm PLC nào).</summary>
    public const string PcScope = "PC";
    public const string PcSourceName = "Máy tính SCADA";

    public const string ConnLost = "SYS-01", PlcStopped = "SYS-02", CommError = "SYS-03",
        SlowResponse = "SYS-04", WriteFailed = "SYS-05", ConfigError = "SYS-06";
    public const string DiskLow = "PC-01", DiskFull = "PC-02", StorageError = "PC-03", UncleanShutdown = "PC-04",
        ClockChanged = "PC-05", Overload = "PC-06", NetworkDown = "PC-07", BackupError = "PC-08";

    public static IReadOnlyList<SystemAlarmDef> All { get; } =
    [
        new(ConnLost, "Mất kết nối PLC", AlarmSeverity.Error, SystemAlarmScope.Station,
            ["PLC tắt nguồn", "Dây mạng lỏng / đứt, switch mất nguồn", "Sai IP hoặc Port trong cài đặt"],
            ["Kiểm tra nguồn PLC và đèn RUN", "Kiểm tra dây mạng và đèn cổng LAN trên PLC, switch, máy tính",
             "Vào Cài đặt → Truyền thông, bấm Kiểm tra kết nối"]),
        new(PlcStopped, "PLC dừng hoặc treo", AlarmSeverity.Error, SystemAlarmScope.Station,
            ["PLC đang ở chế độ STOP", "CPU PLC báo lỗi", "Chương trình PLC không tăng word heartbeat"],
            ["Kiểm tra công tắc RUN/STOP trên PLC", "Đọc lỗi CPU bằng GX Works3 (Diagnostics)",
             "Kiểm tra lệnh tăng heartbeat trong chương trình PLC"]),
        new(CommError, "Lỗi truyền thông", AlarmSeverity.Warning, SystemAlarmScope.Station,
            ["Dải địa chỉ vượt vùng nhớ PLC", "Cài đặt Ethernet của PLC chặn ghi (RUN write)"],
            ["Xem chi tiết lỗi trên thanh alarm", "Kiểm tra dải địa chỉ ở Cài đặt → Truyền thông",
             "Kiểm tra cài đặt Ethernet trong GX Works3"]),
        new(SlowResponse, "Phản hồi PLC chậm", AlarmSeverity.Warning, SystemAlarmScope.Station,
            ["Mạng chập chờn hoặc quá tải", "Dải đọc quá dài so với chu kỳ đọc"],
            ["Kiểm tra dây mạng, switch", "Tăng chu kỳ đọc hoặc giảm độ dài dải ở Cài đặt → Truyền thông"]),
        new(WriteFailed, "Ghi xuống PLC thất bại", AlarmSeverity.Warning, SystemAlarmScope.Station,
            ["Mất kết nối lúc ghi", "PLC không cho ghi khi RUN"],
            ["Kiểm tra kết nối PLC", "Thao tác ghi lại", "Kiểm tra cài đặt cho phép ghi khi RUN của PLC"]),
        new(ConfigError, "Sai cấu hình trạm", AlarmSeverity.Error, SystemAlarmScope.Station,
            ["Dải địa chỉ hoặc tag khai báo sai"],
            ["Vào Cài đặt → Truyền thông, sửa các mục báo đỏ", "Bấm Lưu và áp dụng"]),

        new(DiskLow, "Ổ đĩa dữ liệu sắp đầy", AlarmSeverity.Warning, SystemAlarmScope.Pc,
            ["Dữ liệu lịch sử tích lũy lâu ngày", "File khác chiếm ổ đĩa"],
            ["Xuất dữ liệu cần giữ ra Excel", "Xóa file không cần thiết hoặc chuyển sang ổ khác"]),
        new(DiskFull, "Ổ đĩa dữ liệu đầy", AlarmSeverity.Error, SystemAlarmScope.Pc,
            ["Ổ đĩa còn dưới 1 GB"],
            ["Giải phóng ổ đĩa ngay, nếu không lịch sử sẽ không được lưu", "Báo bộ phận IT"]),
        new(StorageError, "Lỗi lưu dữ liệu", AlarmSeverity.Error, SystemAlarmScope.Pc,
            ["Ổ đĩa đầy hoặc hỏng", "File cơ sở dữ liệu bị khóa / hỏng", "Phần mềm diệt virus chặn ghi"],
            ["Kiểm tra dung lượng ổ đĩa", "Khởi động lại SCADA", "Báo bộ phận IT nếu vẫn lỗi"]),
        new(UncleanShutdown, "SCADA tắt bất thường lần trước", AlarmSeverity.Warning, SystemAlarmScope.Pc,
            ["Mất điện", "Máy tính treo hoặc bị tắt nóng"],
            ["Kiểm tra nguồn điện / UPS của máy tính", "Kiểm tra lịch sử alarm quanh thời điểm tắt"]),
        new(ClockChanged, "Giờ máy tính bị chỉnh", AlarmSeverity.Warning, SystemAlarmScope.Pc,
            ["Có người đổi giờ hệ thống", "Đồng bộ giờ tự động sai"],
            ["Kiểm tra lại giờ máy tính", "Lưu ý: lịch sử quanh thời điểm này có thể lệch giờ"]),
        new(Overload, "Máy tính quá tải", AlarmSeverity.Warning, SystemAlarmScope.Pc,
            ["Chương trình khác chạy nặng", "Bộ nhớ không đủ"],
            ["Tắt chương trình không cần thiết", "Khởi động lại máy tính khi máy dừng"]),
        new(NetworkDown, "Mất kết nối mạng máy tính", AlarmSeverity.Error, SystemAlarmScope.Pc,
            ["Dây mạng máy tính bị rút", "Card mạng bị tắt"],
            ["Kiểm tra dây mạng và đèn cổng LAN của máy tính", "Kiểm tra card mạng trong Windows"]),
        new(BackupError, "Lỗi sao lưu cấu hình", AlarmSeverity.Warning, SystemAlarmScope.Pc,
            ["Thư mục backup bị khóa hoặc ổ đĩa đầy"],
            ["Kiểm tra thư mục config\\backup", "Kiểm tra dung lượng ổ đĩa"]),
    ];

    public static IEnumerable<SystemAlarmDef> For(SystemAlarmScope scope) => All.Where(a => a.Scope == scope);

    public static SystemAlarmDef? Find(string code) =>
        All.FirstOrDefault(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Mã dành cho alarm hệ thống (người dùng không được đặt).</summary>
    public static bool IsReservedCode(string code) =>
        code.StartsWith("SYS-", StringComparison.OrdinalIgnoreCase) || code.StartsWith("PC-", StringComparison.OrdinalIgnoreCase);

    /// <summary>Khóa alarm trong AlarmService. SYS-01/03 giữ khóa cũ CONN/COMWARN để lịch sử cũ vẫn nhận mã.</summary>
    public static string Key(string scopeId, string code) => code switch
    {
        ConnLost => $"{scopeId}/CONN",
        CommError => $"{scopeId}/COMWARN",
        _ => $"{scopeId}/{code}",
    };

    /// <summary>Mã hệ thống từ khóa alarm, ví dụ "PLC1/CONN" → SYS-01, "PC/PC-03" → PC-03. Không phải → null.</summary>
    public static string? CodeFromKey(string key)
    {
        int slash = key.IndexOf('/');
        if (slash < 0) return null;
        var suffix = key[(slash + 1)..];
        if (suffix.Equals("CONN", StringComparison.OrdinalIgnoreCase)) return ConnLost;
        if (suffix.Equals("COMWARN", StringComparison.OrdinalIgnoreCase)) return CommError;
        return Find(suffix)?.Code;
    }

    /// <summary>Hướng dẫn mặc định (bản sao) cho alarm hệ thống.</summary>
    public static AlarmDefinition DefaultGuide(SystemAlarmDef d) => new()
    {
        Code = d.Code, No = -1, Text = d.Text, Severity = d.Severity, Causes = [.. d.Causes], Steps = [.. d.Steps],
    };
}
