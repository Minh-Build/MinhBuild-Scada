using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Scada.Core.Security;

/// <summary>Tài khoản. Chỉ lưu mã băm mật khẩu (PBKDF2-SHA256 + salt), không lưu mật khẩu thật.</summary>
public sealed class UserAccount
{
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public UserLevel Level { get; set; } = UserLevel.Operator;
    public string PasswordHash { get; set; } = "";
    public string Salt { get; set; } = "";
    public bool MustChangePassword { get; set; }
    public bool Enabled { get; set; } = true;

    public UserAccount Clone() => (UserAccount)MemberwiseClone();
}

public static class PasswordHasher
{
    private const int Iterations = 100_000;

    public static (string Hash, string Salt) Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return (Convert.ToBase64String(Derive(password, salt)), Convert.ToBase64String(salt));
    }

    public static bool Verify(string password, string hash, string salt)
    {
        try
        {
            var expected = Convert.FromBase64String(hash);
            var actual = Derive(password, Convert.FromBase64String(salt));
            return CryptographicOperations.FixedTimeEquals(expected, actual);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, 32);
}

/// <summary>
/// Quản lý tài khoản và phiên đăng nhập. Chưa đăng nhập = cấp mặc định (Vận hành).
/// Tài khoản mặc định: admin / admin (bắt buộc đổi mật khẩu lần đầu).
/// </summary>
public sealed class UserService
{
    public const int MinPasswordLength = 4;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;
    private readonly object _lock = new();
    private List<UserAccount> _users;

    public UserService(string path, UserLevel defaultLevel = UserLevel.Operator)
    {
        _path = path;
        DefaultLevel = defaultLevel;
        _users = Load(path);
        if (!_users.Any(u => u.Level == UserLevel.Admin && u.Enabled))
        {
            var (hash, salt) = PasswordHasher.Hash("admin");
            _users.Add(new UserAccount
            {
                Username = "admin", DisplayName = "Quản trị", Level = UserLevel.Admin,
                PasswordHash = hash, Salt = salt, MustChangePassword = true,
            });
            Save();
        }
    }

    public event EventHandler? SessionChanged;

    public UserLevel DefaultLevel { get; }
    public UserAccount? CurrentUser { get; private set; }
    public UserLevel CurrentLevel => CurrentUser?.Level ?? DefaultLevel;
    public string CurrentName => CurrentUser is null ? $"(chưa đăng nhập)" : CurrentUser.DisplayName.Length > 0 ? CurrentUser.DisplayName : CurrentUser.Username;
    public string CurrentUsername => CurrentUser?.Username ?? "-";

    /// <summary>"Tên hiển thị (tên đăng nhập)" — dùng cho nhật ký và người xác nhận alarm.</summary>
    public string CurrentLabel => CurrentUser is null ? "(chưa đăng nhập)" : Label(CurrentUser.Username, CurrentUser.DisplayName);

    /// <summary>Ghép tên: "Nguyễn Văn Minh (minh.nv)"; thiếu một trong hai thì hiện phần còn lại.</summary>
    public static string Label(string username, string displayName)
    {
        username = username?.Trim() ?? "";
        displayName = displayName?.Trim() ?? "";
        if (username.Length == 0) return displayName;
        if (displayName.Length == 0 || string.Equals(displayName, username, StringComparison.OrdinalIgnoreCase)) return username;
        return $"{displayName} ({username})";
    }
    public bool IsLoggedIn => CurrentUser is not null;

    public bool Can(UserLevel required) => CurrentLevel >= required;

    public IReadOnlyList<UserAccount> GetUsers()
    {
        lock (_lock) return _users.Select(u => u.Clone()).OrderByDescending(u => u.Level).ThenBy(u => u.Username).ToList();
    }

    /// <summary>Đăng nhập. Trả về null nếu thành công, hoặc thông báo lỗi.</summary>
    public string? Login(string username, string password)
    {
        UserAccount? user;
        lock (_lock) user = _users.FirstOrDefault(u => string.Equals(u.Username, username.Trim(), StringComparison.OrdinalIgnoreCase));
        if (user is null || !PasswordHasher.Verify(password, user.PasswordHash, user.Salt))
            return "Sai tên đăng nhập hoặc mật khẩu";
        if (!user.Enabled) return "Tài khoản đã bị khóa";
        CurrentUser = user.Clone();
        SessionChanged?.Invoke(this, EventArgs.Empty);
        return null;
    }

    public void Logout()
    {
        if (CurrentUser is null) return;
        CurrentUser = null;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Đổi mật khẩu của người đang đăng nhập.</summary>
    public string? ChangeOwnPassword(string oldPassword, string newPassword)
    {
        if (CurrentUser is null) return "Chưa đăng nhập";
        lock (_lock)
        {
            var user = _users.First(u => u.Username == CurrentUser.Username);
            if (!PasswordHasher.Verify(oldPassword, user.PasswordHash, user.Salt)) return "Mật khẩu cũ không đúng";
            if (CheckPassword(newPassword) is { } err) return err;
            if (newPassword == oldPassword) return "Mật khẩu mới phải khác mật khẩu cũ";
            (user.PasswordHash, user.Salt) = PasswordHasher.Hash(newPassword);
            user.MustChangePassword = false;
            CurrentUser = user.Clone();
            Save();
        }
        return null;
    }

    /// <summary>Thêm hoặc sửa tài khoản (Quản trị). password = null: giữ mật khẩu cũ.</summary>
    public string? SaveUser(UserAccount input, string? password)
    {
        var username = input.Username.Trim();
        if (username.Length == 0) return "Tên đăng nhập không được trống";
        lock (_lock)
        {
            var user = _users.FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
            bool isNew = user is null;
            if (isNew && string.IsNullOrEmpty(password)) return "Tài khoản mới phải có mật khẩu";
            if (!string.IsNullOrEmpty(password) && CheckPassword(password) is { } err) return err;

            // Không được bỏ quyền / khóa Quản trị cuối cùng
            if (user is { Level: UserLevel.Admin, Enabled: true } && (input.Level != UserLevel.Admin || !input.Enabled)
                && _users.Count(u => u.Level == UserLevel.Admin && u.Enabled) == 1)
                return "Phải còn ít nhất 1 tài khoản Quản trị đang hoạt động";

            user ??= new UserAccount { Username = username };
            user.DisplayName = input.DisplayName.Trim();
            user.Level = input.Level;
            user.Enabled = input.Enabled;
            if (!string.IsNullOrEmpty(password))
            {
                (user.PasswordHash, user.Salt) = PasswordHasher.Hash(password);
                user.MustChangePassword = true; // người dùng tự đổi lại khi đăng nhập
            }
            if (isNew) _users.Add(user);
            Save();
        }
        return null;
    }

    public string? DeleteUser(string username)
    {
        lock (_lock)
        {
            var user = _users.FirstOrDefault(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
            if (user is null) return "Không có tài khoản này";
            if (CurrentUser is not null && string.Equals(CurrentUser.Username, username, StringComparison.OrdinalIgnoreCase))
                return "Không thể xóa tài khoản đang đăng nhập";
            if (user.Level == UserLevel.Admin && _users.Count(u => u.Level == UserLevel.Admin && u.Enabled) <= 1)
                return "Phải còn ít nhất 1 tài khoản Quản trị";
            _users.Remove(user);
            Save();
        }
        return null;
    }

    public static string? CheckPassword(string password) =>
        password.Length < MinPasswordLength ? $"Mật khẩu phải có ít nhất {MinPasswordLength} ký tự" : null;

    private void Save()
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_users, JsonOptions), new UTF8Encoding(false));
        File.Move(temp, _path, overwrite: true);
    }

    private static List<UserAccount> Load(string path)
    {
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<List<UserAccount>>(File.ReadAllText(path), JsonOptions) ?? [];
    }
}
