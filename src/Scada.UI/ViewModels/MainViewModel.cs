using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Security;
using Scada.Core.Tags;
using Scada.UI.Services;
using Scada.UI.Views;

namespace Scada.UI.ViewModels;

/// <summary>Cửa sổ chính: thanh trên (PLC, người dùng), menu trái, thanh alarm dưới, trang đang mở.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly DispatcherTimer _timer;
    private object _currentPage;
    private string _pageKey = "Overview";
    private DeviceItemViewModel? _selectedDevice;
    private DateTime _now = DateTime.Now;
    private int _activeAlarmCount;
    private string _latestAlarmText = "Không có alarm";
    private volatile bool _alarmsDirty = true;
    private DateTime _lastActivity = DateTime.Now;

    public MainViewModel(AppHost host)
    {
        Host = host;
        Loc.Apply(host.Options.Language);
        Overview = new OverviewViewModel(this);
        Dashboard = new DashboardViewModel(this);
        Alarms = new AlarmsViewModel(this);
        Settings = new SettingsViewModel(this);
        Accounts = new AccountsViewModel(this);
        LogPage = new LogViewModel(host);
        _currentPage = Overview;

        NavigateCommand = new RelayCommand<string>(Navigate);
        AckAllCommand = new RelayCommand(AckAll);
        LoginCommand = new RelayCommand(Login);
        LogoutCommand = new RelayCommand(Logout);
        ChangePasswordCommand = new RelayCommand(ChangePassword);

        host.AlarmService.Changed += (_, _) => _alarmsDirty = true;
        host.Users.SessionChanged += (_, _) => OnSessionChanged();

        BuildDevices();

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
    }

    public AppHost Host { get; }
    public UserService Users => Host.Users;

    public OverviewViewModel Overview { get; }
    public DashboardViewModel Dashboard { get; }
    public AlarmsViewModel Alarms { get; }
    public SettingsViewModel Settings { get; }
    public AccountsViewModel Accounts { get; }
    public LogViewModel LogPage { get; }

    public RelayCommand<string> NavigateCommand { get; }
    public RelayCommand AckAllCommand { get; }
    public RelayCommand LoginCommand { get; }
    public RelayCommand LogoutCommand { get; }
    public RelayCommand ChangePasswordCommand { get; }

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = [];

    /// <summary>Trạm đang bật (combo box Chi tiết trạm). Trạm tắt trong Cài đặt không hiện, giống trang Tổng quan.</summary>
    public ObservableCollection<DeviceItemViewModel> ActiveDevices { get; } = [];

    /// <summary>PLC đang xem (Tổng quan, Giám sát). Đổi ở thanh trên.</summary>
    public DeviceItemViewModel? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (!SetProperty(ref _selectedDevice, value)) return;
            Dashboard.OnDeviceChanged();
        }
    }

    public string MachineName => Host.Options.MachineName;

    // ----- Ngôn ngữ -----
    public IReadOnlyList<LanguageOption> Languages => Loc.Languages;

    public LanguageOption SelectedLanguage
    {
        get => Loc.Languages.First(l => l.Code == Loc.Current);
        set
        {
            if (value is null || value.Code == Loc.Current) return;
            Loc.Apply(value.Code);
            Host.Options.Language = value.Code;
            try { Scada.Data.JsonFile.Save(AppHost.SettingsPath, Host.Options); }
            catch (Exception ex) { Serilog.Log.Warning(ex, "Không lưu được ngôn ngữ"); }
            OnPropertyChanged();
            Dashboard.Interface.Build();
        }
    }
    public string VersionText => "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "?");

    public object CurrentPage { get => _currentPage; private set => SetProperty(ref _currentPage, value); }

    /// <summary>Trang đang mở (menu trái bind 2 chiều vào đây).</summary>
    public string PageKey
    {
        get => _pageKey;
        set { if (_pageKey != value) Navigate(value); }
    }
    public DateTime Now { get => _now; private set => SetProperty(ref _now, value); }

    public int ActiveAlarmCount
    {
        get => _activeAlarmCount;
        private set { if (SetProperty(ref _activeAlarmCount, value)) OnPropertyChanged(nameof(HasActiveAlarm)); }
    }
    public bool HasActiveAlarm => ActiveAlarmCount > 0;
    public string LatestAlarmText { get => _latestAlarmText; private set => SetProperty(ref _latestAlarmText, value); }

    // ----- Phiên đăng nhập -----
    public bool IsLoggedIn => Users.IsLoggedIn;
    public string UserText => $"{Users.CurrentName}  ·  {Permissions.LevelName(Users.CurrentLevel)}";
    public bool CanViewAccounts => Users.Can(Permissions.ViewAudit);

    public bool Can(UserLevel level) => Users.Can(level);

    /// <summary>Kiểm tra quyền; nếu thiếu thì báo cho người dùng.</summary>
    public bool Demand(UserLevel level, string action)
    {
        if (Users.Can(level)) return true;
        MessageBox.Show($"Cần quyền {Permissions.LevelName(level)} để {action}.\nHãy đăng nhập tài khoản có quyền.",
            "Không đủ quyền", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    /// <summary>Gọi khi có thao tác chuột/bàn phím (để tự đăng xuất khi không dùng).</summary>
    public void NotifyActivity() => _lastActivity = DateTime.Now;

    // ----- Thao tác PLC dùng chung cho các trang -----

    /// <summary>Thời gian chờ PLC tự reset bit nút nhấn nhả trước khi SCADA hủy lệnh.</summary>
    public static readonly TimeSpan PulseAckTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Bấm nút trong dải Ghi Bit: Nhấn nhả → ghi 1, PLC xử lý xong tự reset về 0; Bật/tắt → đảo trạng thái.
    /// Không gửi lệnh khi trạm mất kết nối hoặc PLC dừng. Nút nhấn nhả: PLC không reset trong 2 s thì SCADA
    /// tự ghi 0 (hủy lệnh) — tránh lệnh "treo" rồi máy tự chạy khi PLC RUN lại.
    /// </summary>
    public async Task PressAsync(DeviceItemViewModel device, TagItemViewModel tag)
    {
        var need = (UserLevel)Math.Max((int)Permissions.Control, (int)tag.Definition.WriteLevel);
        if (!Demand(need, $"bấm '{tag.DisplayName}'")) return;
        var service = device.Service;
        if (!service.IsAlive)
        {
            MessageBox.Show($"Không gửi lệnh '{tag.DisplayName}': {service.LostReason ?? "trạm mất kết nối"}.",
                "Không gửi được lệnh", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        double value = tag.IsToggle ? (tag.IsOn ? 0 : 1) : 1;
        try
        {
            await service.WriteAsync(tag.Name, value);
            var written = DateTime.Now;
            await Host.Audit.LogAsync("Điều khiển", $"[{device.Name}] {tag.DisplayName} ({tag.Address}) = {(value != 0 ? "ON" : "OFF")}");
            if (!tag.IsToggle && !await WaitPlcResetAsync(service, tag.Name, written))
            {
                await service.WriteAsync(tag.Name, 0);
                await Host.Audit.LogAsync("Điều khiển", $"[{device.Name}] {tag.DisplayName} ({tag.Address}) = OFF (PLC không reset trong {PulseAckTimeout.TotalSeconds:0} s, SCADA hủy lệnh)");
                MessageBox.Show($"PLC không xử lý lệnh '{tag.DisplayName}' trong {PulseAckTimeout.TotalSeconds:0} giây.\nSCADA đã hủy lệnh ({tag.Address} = 0).",
                    "PLC không phản hồi lệnh", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không ghi được '{tag.DisplayName}':\n{ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Chờ PLC reset bit nút nhấn nhả về 0 (đọc lại theo chu kỳ dải Ghi Bit).</summary>
    private static async Task<bool> WaitPlcResetAsync(Scada.Core.Devices.DeviceService service, string tagName, DateTime written)
    {
        var until = written + PulseAckTimeout;
        while (DateTime.Now < until)
        {
            await Task.Delay(100);
            // Chỉ tin lần đọc SAU khi ghi (lần đọc trước đó có thể còn giá trị 0 cũ)
            if (service.Find(tagName) is { IsGood: true } t && t.Timestamp > written && t.Value == 0) return true;
        }
        return false;
    }

    /// <summary>Ghi giá trị Word (có xác nhận, kiểm tra quyền và Min/Max).</summary>
    public async Task<string> WriteWordAsync(DeviceItemViewModel device, TagItemViewModel tag, string text)
    {
        if (!Demand(tag.Definition.WriteLevel, $"ghi '{tag.DisplayName}'")) return "Không đủ quyền";
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            return "Giá trị không phải số";
        if (tag.Definition.Min is { } min && value < min) return $"Giá trị nhỏ hơn Min ({min})";
        if (tag.Definition.Max is { } max && value > max) return $"Giá trị lớn hơn Max ({max})";

        var confirm = MessageBox.Show(
            $"Ghi {value} {tag.Unit} vào '{tag.DisplayName}' ({tag.Address}) của {device.Name}?\nGiá trị hiện tại: {tag.DisplayValue}",
            "Xác nhận ghi PLC", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return "Đã hủy";

        try
        {
            var old = tag.DisplayValue;
            await device.Service.WriteAsync(tag.Name, value);
            await Host.Audit.LogAsync("Ghi PLC", $"[{device.Name}] {tag.DisplayName} ({tag.Address}): {old} → {value}");
            return $"Đã ghi {tag.Name} = {value}";
        }
        catch (Exception ex)
        {
            return "Lỗi: " + ex.Message;
        }
    }

    /// <summary>Bấm thẻ trạm ở Tổng quan: mở trang Chi tiết của trạm đó.</summary>
    public void OpenStation(DeviceItemViewModel device)
    {
        SelectedDevice = device;
        Navigate("Dashboard");
    }

    /// <summary>Dựng lại danh sách PLC sau khi khởi động hoặc đổi cấu hình.</summary>
    public void BuildDevices()
    {
        var selectedId = SelectedDevice?.Id;
        Devices.Clear();
        ActiveDevices.Clear();
        foreach (var d in Host.Devices.Devices) Devices.Add(new DeviceItemViewModel(d));
        foreach (var d in Devices.Where(d => d.Enabled)) ActiveDevices.Add(d);
        SelectedDevice = ActiveDevices.FirstOrDefault(d => d.Id == selectedId) ?? ActiveDevices.FirstOrDefault()
            ?? Devices.FirstOrDefault();
        Overview.Build(Devices);
        Dashboard.OnDeviceChanged();
        _alarmsDirty = true;
    }

    private void Navigate(string? key)
    {
        key ??= "Overview";
        var previous = CurrentPage;
        CurrentPage = key switch
        {
            "Dashboard" => Dashboard,
            "Alarms" => Alarms,
            "Settings" => Settings,
            "Accounts" => Accounts,
            "Log" => LogPage,
            _ => Overview,
        };
        _pageKey = CurrentPage == Overview ? "Overview" : key;
        OnPropertyChanged(nameof(PageKey));
        if (CurrentPage is AlarmsViewModel) Alarms.Refresh();
        if (CurrentPage is AlarmsViewModel && previous is not AlarmsViewModel) { Alarms.OnOpened(); Alarms.Catalog.Reload(); }
        if (previous is AlarmsViewModel && CurrentPage is not AlarmsViewModel) Alarms.Catalog.OnLeaving();
        if (previous is SettingsViewModel && CurrentPage is not SettingsViewModel) Settings.OnLeaving();
        if (CurrentPage is SettingsViewModel && previous is not SettingsViewModel) Settings.OnOpened();
        if (CurrentPage is AccountsViewModel) Accounts.OnOpened();
    }

    private void AckAll()
    {
        if (!Demand(Permissions.AckAlarm, "xác nhận alarm")) return;
        Host.AlarmService.AcknowledgeAll(Users.CurrentName);
        _ = Host.Audit.LogAsync("Xác nhận alarm", "Tất cả");
    }

    private void Login()
    {
        var dlg = new LoginWindow(Users, (user, reason) => _ = Host.Audit.LogAsync("Đăng nhập sai", $"{user}: {reason}"))
        { Owner = Application.Current.MainWindow };
        if (dlg.ShowDialog() != true) return;
        _ = Host.Audit.LogAsync("Đăng nhập", Users.CurrentUsername);
        if (Users.CurrentUser?.MustChangePassword == true)
        {
            MessageBox.Show("Tài khoản này phải đổi mật khẩu trước khi sử dụng.", "Đổi mật khẩu",
                MessageBoxButton.OK, MessageBoxImage.Information);
            var change = new ChangePasswordWindow(Users) { Owner = Application.Current.MainWindow };
            if (change.ShowDialog() == true) _ = Host.Audit.LogAsync("Đổi mật khẩu", Users.CurrentUsername);
            else Logout();
        }
    }

    private void Logout()
    {
        if (!Users.IsLoggedIn) return;
        _ = Host.Audit.LogAsync("Đăng xuất", Users.CurrentUsername);
        Users.Logout();
    }

    private void ChangePassword()
    {
        if (!Users.IsLoggedIn) return;
        var dlg = new ChangePasswordWindow(Users) { Owner = Application.Current.MainWindow };
        if (dlg.ShowDialog() == true) _ = Host.Audit.LogAsync("Đổi mật khẩu", Users.CurrentUsername);
    }

    /// <summary>Tên cấp vừa đổi (Cài đặt → Chung): cập nhật chữ đang hiện.</summary>
    public void RefreshLevelTexts()
    {
        OnPropertyChanged(nameof(UserText));
        Accounts.OnSessionChanged();
    }

    private void OnSessionChanged()
    {
        OnPropertyChanged(nameof(IsLoggedIn));
        OnPropertyChanged(nameof(UserText));
        OnPropertyChanged(nameof(CanViewAccounts));
        Settings.OnSessionChanged();
        Accounts.OnSessionChanged();
        Alarms.Catalog.OnSessionChanged();
        if (CurrentPage is AccountsViewModel && !CanViewAccounts) Navigate("Overview");
    }

    private void Refresh()
    {
        Now = DateTime.Now;

        // Tự đăng xuất khi không thao tác
        int minutes = Host.Options.AutoLogoutMinutes;
        if (minutes > 0 && Users.IsLoggedIn && DateTime.Now - _lastActivity > TimeSpan.FromMinutes(minutes))
        {
            _ = Host.Audit.LogAsync("Tự đăng xuất", $"{Users.CurrentUsername} (không thao tác {minutes} phút)");
            Users.Logout();
        }

        foreach (var d in Devices)
        {
            if (d == SelectedDevice) d.Refresh();
            else d.RefreshStatus();
        }

        if (_alarmsDirty)
        {
            _alarmsDirty = false;
            var current = Host.AlarmService.GetCurrent();
            ActiveAlarmCount = current.Count(a => a.IsActive);
            var latest = current.FirstOrDefault(a => a.IsActive) ?? current.FirstOrDefault();
            LatestAlarmText = latest is null
                ? "Không có alarm"
                : $"{latest.TimeOn:HH:mm:ss}  [{latest.Source}] {latest.Text}" + (latest.IsActive ? "" : "  (đã hết, chờ xác nhận)");
            Alarms.Refresh();
        }

        Overview.Refresh();
        Dashboard.Refresh(CurrentPage == Dashboard);
        if (CurrentPage is LogViewModel) LogPage.Refresh();
        if (CurrentPage is SettingsViewModel) Settings.RefreshStatus();
    }

    public void Stop() => _timer.Stop();

    public void RaiseMachineName() => OnPropertyChanged(nameof(MachineName));

    /// <summary>Tag theo tên trong PLC đang xem (dùng cho Tổng quan).</summary>
    public TagState? FindTag(string name) => SelectedDevice?.Find(name);
}
