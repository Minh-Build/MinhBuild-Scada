namespace Scada.Core.Security;

/// <summary>Cấp người dùng. Số càng lớn quyền càng cao.</summary>
public enum UserLevel
{
    Viewer = 0,    // Xem
    Operator = 1,  // Vận hành (mặc định khi chưa đăng nhập)
    Engineer = 2,  // Kỹ thuật
    Admin = 3,     // Quản trị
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

    public static string LevelName(UserLevel level) => level switch
    {
        UserLevel.Viewer => "Xem",
        UserLevel.Operator => "Vận hành",
        UserLevel.Engineer => "Kỹ thuật",
        UserLevel.Admin => "Quản trị",
        _ => level.ToString(),
    };
}
