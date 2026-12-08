using Scada.Core.Security;

namespace Scada.Core.Config;

/// <summary>Cấu hình chung, lưu trong config/appsettings.json. Cấu hình PLC nằm trong config/plcs.json.</summary>
public sealed class ScadaOptions
{
    public string MachineName { get; set; } = "DÂY CHUYỀN A";

    /// <summary>Không dùng từ v0.9 (SCADA không lưu lịch sử giá trị tag). Giữ để đọc file cũ.</summary>
    public int TagLogIntervalSec { get; set; } = 10;

    public string DataFolder { get; set; } = "data";
    public string LogFolder { get; set; } = "logs";
    public int LogRetentionDays { get; set; } = 30;
    public int DataRetentionDays { get; set; } = 365;

    /// <summary>Ngôn ngữ giao diện: vi (mặc định), en, ko.</summary>
    public string Language { get; set; } = "vi";

    /// <summary>Cấp khi chưa đăng nhập.</summary>
    public UserLevel DefaultLevel { get; set; } = UserLevel.Operator;

    /// <summary>Tự đăng xuất sau bao nhiêu phút không thao tác. 0 = không tự đăng xuất.</summary>
    public int AutoLogoutMinutes { get; set; } = 10;

    /// <summary>Tên tự đặt cho cấp người dùng (Cấp 1 = quyền cao nhất). Trống = chỉ hiện số.</summary>
    public string Level1Name { get; set; } = "";
    public string Level2Name { get; set; } = "";
    public string Level3Name { get; set; } = "";
    public string Level4Name { get; set; } = "";

    public void ApplyLevelNames() => Permissions.SetLevelNames(Level1Name, Level2Name, Level3Name, Level4Name);

    public DashboardOptions Dashboard { get; set; } = new();
}

public sealed class DashboardOptions
{
    /// <summary>Tên tag báo máy đang chạy (dùng chung cho mọi PLC).</summary>
    public string RunningTag { get; set; } = "Running";
}
