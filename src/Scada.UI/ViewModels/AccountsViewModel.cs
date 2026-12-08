using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Scada.Core.History;
using Scada.Core.Security;
using Scada.Data;

namespace Scada.UI.ViewModels;

public sealed class UserRow(UserAccount user)
{
    public UserAccount User { get; } = user;
    public string Username => User.Username;
    public string DisplayName => User.DisplayName;
    public string LevelText => Permissions.LevelName(User.Level);
    public string StateText => !User.Enabled ? "Đã khóa" : User.MustChangePassword ? "Chờ đổi mật khẩu" : "Hoạt động";
}

/// <summary>Trang Tài khoản &amp; Nhật ký: quản lý người dùng (Cấp 1), xem nhật ký thao tác (Cấp 2).</summary>
public sealed class AccountsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private UserRow? _selected;
    private string _editUsername = "";
    private string _editDisplayName = "";
    private UserLevel _editLevel = UserLevel.Operator;
    private bool _editEnabled = true;
    private bool _isNew = true;
    private string _userStatus = "";
    private DateTime _from = DateTime.Today;
    private DateTime _to = DateTime.Today;
    private string _auditStatus = "";
    private List<AuditEntry> _lastAudit = [];

    public AccountsViewModel(MainViewModel main)
    {
        _main = main;
        NewUserCommand = new RelayCommand(NewUser, () => CanManage);
        DeleteUserCommand = new RelayCommand(DeleteUser, () => CanManage && Selected is not null);
        LoadAuditCommand = new AsyncRelayCommand(LoadAuditAsync);
        ExportAuditCommand = new AsyncRelayCommand(ExportAuditAsync);
    }

    public ObservableCollection<UserRow> Users { get; } = [];
    public ObservableCollection<AuditEntry> Audit { get; } = [];

    public IReadOnlyList<Option<UserLevel>> Levels =>
    [
        new(UserLevel.Admin, Permissions.LevelName(UserLevel.Admin)),
        new(UserLevel.Engineer, Permissions.LevelName(UserLevel.Engineer)),
        new(UserLevel.Operator, Permissions.LevelName(UserLevel.Operator)),
    ];

    public RelayCommand NewUserCommand { get; }
    public RelayCommand DeleteUserCommand { get; }
    public AsyncRelayCommand LoadAuditCommand { get; }
    public AsyncRelayCommand ExportAuditCommand { get; }

    public bool CanManage => _main.Can(Permissions.ManageUsers);

    public UserRow? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            if (value is not null)
            {
                EditUsername = value.Username;
                EditDisplayName = value.DisplayName;
                EditLevel = value.User.Level;
                EditEnabled = value.User.Enabled;
                IsNew = false;
            }
            DeleteUserCommand.NotifyCanExecuteChanged();
        }
    }

    public string EditUsername { get => _editUsername; set => SetProperty(ref _editUsername, value); }
    public string EditDisplayName { get => _editDisplayName; set => SetProperty(ref _editDisplayName, value); }
    public UserLevel EditLevel { get => _editLevel; set => SetProperty(ref _editLevel, value); }
    public bool EditEnabled { get => _editEnabled; set => SetProperty(ref _editEnabled, value); }
    public bool IsNew { get => _isNew; private set { if (SetProperty(ref _isNew, value)) OnPropertyChanged(nameof(FormTitle)); } }
    public string FormTitle => IsNew ? "Thêm tài khoản mới" : $"Sửa tài khoản: {EditUsername}";
    public string UserStatus { get => _userStatus; private set => SetProperty(ref _userStatus, value); }

    public DateTime From { get => _from; set => SetProperty(ref _from, value); }
    public DateTime To { get => _to; set => SetProperty(ref _to, value); }
    public string AuditStatus { get => _auditStatus; private set => SetProperty(ref _auditStatus, value); }

    public void OnOpened()
    {
        LoadUsers();
        _ = LoadAuditAsync();
    }

    public void OnSessionChanged()
    {
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(Levels));
        NewUserCommand.NotifyCanExecuteChanged();
        DeleteUserCommand.NotifyCanExecuteChanged();
        LoadUsers();
    }

    /// <summary>Lưu tài khoản (gọi từ View vì mật khẩu lấy từ PasswordBox). password rỗng = giữ mật khẩu cũ.</summary>
    public void SaveUser(string password)
    {
        if (!_main.Demand(Permissions.ManageUsers, "quản lý tài khoản")) return;
        var input = new UserAccount { Username = EditUsername, DisplayName = EditDisplayName, Level = EditLevel, Enabled = EditEnabled };
        if (!IsNew && !string.Equals(Selected?.Username, EditUsername.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            UserStatus = "Không đổi được tên đăng nhập. Hãy tạo tài khoản mới.";
            return;
        }
        if (IsNew && _main.Users.GetUsers().Any(u => string.Equals(u.Username, EditUsername.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            UserStatus = "Tên đăng nhập đã tồn tại";
            return;
        }
        var error = _main.Users.SaveUser(input, string.IsNullOrEmpty(password) ? null : password);
        if (error is not null)
        {
            UserStatus = error;
            return;
        }
        var detail = $"{input.Username} ({Permissions.LevelName(input.Level)}{(input.Enabled ? "" : ", khóa")})" +
                     (string.IsNullOrEmpty(password) ? "" : ", đặt mật khẩu mới");
        _ = _main.Host.Audit.LogAsync(IsNew ? "Thêm tài khoản" : "Sửa tài khoản", detail);
        UserStatus = $"Đã lưu tài khoản {input.Username}" + (string.IsNullOrEmpty(password) ? "" : " (người dùng phải đổi mật khẩu khi đăng nhập)");
        LoadUsers(input.Username);
    }

    private void NewUser()
    {
        Selected = null;
        EditUsername = "";
        EditDisplayName = "";
        EditLevel = UserLevel.Operator;
        EditEnabled = true;
        IsNew = true;
        UserStatus = "Nhập thông tin và mật khẩu ban đầu, rồi bấm Lưu";
    }

    private void DeleteUser()
    {
        if (Selected is not { } row || !_main.Demand(Permissions.ManageUsers, "xóa tài khoản")) return;
        if (MessageBox.Show($"Xóa tài khoản '{row.Username}'?", "Xóa tài khoản", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var error = _main.Users.DeleteUser(row.Username);
        if (error is not null)
        {
            UserStatus = error;
            return;
        }
        _ = _main.Host.Audit.LogAsync("Xóa tài khoản", row.Username);
        UserStatus = $"Đã xóa {row.Username}";
        LoadUsers();
        NewUser();
    }

    private void LoadUsers(string? select = null)
    {
        var keep = select ?? Selected?.Username;
        Users.Clear();
        if (!CanManage) return;
        foreach (var u in _main.Users.GetUsers()) Users.Add(new UserRow(u));
        _selected = null;
        Selected = Users.FirstOrDefault(u => u.Username == keep);
    }

    private async Task LoadAuditAsync()
    {
        if (!_main.Can(Permissions.ViewAudit)) return;
        try
        {
            _lastAudit = (await _main.Host.HistoryStore.GetAuditAsync(From.Date, To.Date.AddDays(1))).ToList();
            Audit.Clear();
            foreach (var e in _lastAudit) Audit.Add(e);
            AuditStatus = $"{_lastAudit.Count} thao tác từ {From:dd'/'MM'/'yyyy} đến {To:dd'/'MM'/'yyyy}";
        }
        catch (Exception ex)
        {
            AuditStatus = "Lỗi: " + ex.Message;
        }
    }

    private async Task ExportAuditAsync()
    {
        if (!_main.Demand(Permissions.ViewAudit, "xuất nhật ký")) return;
        var dlg = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"NhatKy_{From:yyyyMMdd}-{To:yyyyMMdd}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var list = await _main.Host.HistoryStore.GetAuditAsync(From.Date, To.Date.AddDays(1));
            await Task.Run(() => ExcelService.ExportAudit(dlg.FileName, list));
            AuditStatus = $"Đã xuất {list.Count} dòng → {dlg.FileName}";
        }
        catch (Exception ex)
        {
            AuditStatus = "Lỗi: " + ex.Message;
        }
    }
}
