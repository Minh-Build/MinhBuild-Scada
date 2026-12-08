using Scada.Core.Security;

namespace Scada.Tests;

public sealed class SecurityTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"users_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        try { File.Delete(_path); } catch { /* bỏ qua */ }
    }

    [Fact]
    public void PasswordHash_VerifiesAndSalts()
    {
        var (h1, s1) = PasswordHasher.Hash("abc123");
        var (h2, s2) = PasswordHasher.Hash("abc123");
        Assert.NotEqual(h1, h2);
        Assert.NotEqual(s1, s2);
        Assert.True(PasswordHasher.Verify("abc123", h1, s1));
        Assert.False(PasswordHasher.Verify("abc124", h1, s1));
    }

    [Fact]
    public void DefaultAdmin_Login_ChangePassword()
    {
        var users = new UserService(_path);
        Assert.Equal(UserLevel.Operator, users.CurrentLevel); // chưa đăng nhập = Vận hành
        Assert.False(users.Can(Permissions.EditAddress));
        Assert.DoesNotContain("\"Password\"", File.ReadAllText(_path)); // chỉ lưu mã băm, không lưu mật khẩu thật

        Assert.NotNull(users.Login("admin", "sai"));
        Assert.Null(users.Login("ADMIN", "admin"));
        Assert.True(users.CurrentUser!.MustChangePassword);
        Assert.True(users.Can(Permissions.ManageUsers));

        Assert.NotNull(users.ChangeOwnPassword("admin", "12"));       // quá ngắn
        Assert.Null(users.ChangeOwnPassword("admin", "minh2026"));
        users.Logout();
        Assert.Equal(UserLevel.Operator, users.CurrentLevel);

        var again = new UserService(_path); // đọc lại từ file
        Assert.NotNull(again.Login("admin", "admin"));
        Assert.Null(again.Login("admin", "minh2026"));
        Assert.False(again.CurrentUser!.MustChangePassword);
    }

    [Fact]
    public void ManageUsers_Rules()
    {
        var users = new UserService(_path);
        users.Login("admin", "admin");
        Assert.Null(users.SaveUser(new UserAccount { Username = "kt1", DisplayName = "Kỹ thuật 1", Level = UserLevel.Engineer }, "1234"));
        Assert.NotNull(users.SaveUser(new UserAccount { Username = "vh1", Level = UserLevel.Operator }, null)); // mới phải có mật khẩu
        Assert.NotNull(users.SaveUser(new UserAccount { Username = "admin", Level = UserLevel.Engineer, Enabled = true }, null)); // admin cuối
        Assert.NotNull(users.DeleteUser("admin")); // đang đăng nhập

        users.Logout();
        Assert.Null(users.Login("kt1", "1234"));
        Assert.True(users.Can(Permissions.EditAddress));
        Assert.False(users.Can(Permissions.ManageUsers));
    }

    [Fact]
    public void LevelName_NumberSmallIsHigh_WithCustomName()
    {
        try
        {
            Permissions.SetLevelNames("", "", "", "");
            Assert.Equal("Cấp 1", Permissions.LevelName(UserLevel.Admin));
            Assert.Equal("Cấp 2", Permissions.LevelName(UserLevel.Engineer));
            Assert.Equal("Cấp 3", Permissions.LevelName(UserLevel.Operator));
            Assert.Equal("Cấp 4", Permissions.LevelName(UserLevel.Viewer));
            Permissions.SetLevelNames("Giám đốc", " Trưởng ca ");
            Assert.Equal("Cấp 2 · Trưởng ca", Permissions.LevelName(UserLevel.Engineer));
            Assert.Equal("Cấp 3", Permissions.LevelName(UserLevel.Operator));
        }
        finally
        {
            Permissions.SetLevelNames();
        }
    }
}
