namespace Scada.Core.Security;

/// <summary>Cấp người dùng (giá trị enum: số càng lớn quyền càng cao). Hiển thị: Cấp 1 (cao nhất) … Cấp 4.</summary>
public enum UserLevel
{
    Viewer = 0,    // Cấp 4 (xem)
    Operator = 1,  // Cấp 3 (mặc định khi chưa đăng nhập)
    Engineer = 2,  // Cấp 2
    Admin = 3,     // Cấp 1
}

/// <summary>Bảng quyền: chức năng → cấp tối thiểu.</summary>
public static class Permissions
{
    public const UserLevel AckAlarm = UserLevel.Operator;
    public const UserLevel Control = UserLevel.Operator;
    public const UserLevel ExportExcel = UserLevel.Operator;
    public const UserLevel EditTags = UserLevel.Engineer;
    public const UserLevel EditAddress = UserLevel.Engineer;
    public const UserLevel EditCommunication = UserLevel.Engineer;
    public const UserLevel EditAlarms = UserLevel.Engineer;
    public const UserLevel ViewAudit = UserLevel.Engineer;
    public const UserLevel ExitApp = UserLevel.Engineer;
    public const UserLevel ManageUsers = UserLevel.Admin;

    private static string[] _names = ["", "", "", ""];

    /// <summary>Số cấp hiển thị: số nhỏ = quyền cao. Admin = Cấp 1, Engineer = 2, Operator = 3, Viewer = 4.</summary>
    public static int LevelNumber(UserLevel level) => level switch
    {
        UserLevel.Admin => 1,
        UserLevel.Engineer => 2,
        UserLevel.Operator => 3,
        _ => 4,
    };

    /// <summary>Tên tự đặt cho Cấp 1..4 (Cài đặt → Chung). Trống = chỉ hiện số.</summary>
    public static void SetLevelNames(params string?[] names) =>
        _names = Enumerable.Range(0, 4).Select(i => i < names.Length ? (names[i] ?? "").Trim() : "").ToArray();

    /// <summary>"Cấp 2" hoặc "Cấp 2 · Trưởng ca" nếu có tên tự đặt.</summary>
    public static string LevelName(UserLevel level)
    {
        int n = LevelNumber(level);
        var name = _names[n - 1];
        return name.Length > 0 ? $"Cấp {n} · {name}" : $"Cấp {n}";
    }
}
