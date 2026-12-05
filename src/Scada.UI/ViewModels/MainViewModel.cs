using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

/// <summary>Cửa sổ chính: thanh trên, menu trái, thanh alarm dưới, trang đang mở.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly DispatcherTimer _timer;
    private object _currentPage;
    private string _currentPageKey = "Dashboard";
    private DateTime _now = DateTime.Now;
    private bool _plcConnected;
    private string _plcStatusText = "Đang kết nối...";
    private int _activeAlarmCount;
    private string _latestAlarmText = "Không có alarm";
    private volatile bool _alarmsDirty = true;

    public MainViewModel(AppHost host)
    {
        _host = host;
        Tags = host.TagService.Tags.Select(t => new TagItemViewModel(t)).ToList();

        Dashboard = new DashboardViewModel(host, Tags);
        TagsPage = new TagsViewModel(host, Tags);
        Alarms = new AlarmsViewModel(host);
        Data = new DataViewModel(host);
        Settings = new SettingsViewModel(host);
        LogPage = new LogViewModel(host);
        _currentPage = Dashboard;

        NavigateCommand = new RelayCommand<string>(Navigate);
        AckAllCommand = new RelayCommand(() => _host.AlarmService.AcknowledgeAll());

        _host.AlarmService.Changed += (_, _) => _alarmsDirty = true;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
    }

    public IReadOnlyList<TagItemViewModel> Tags { get; }

    public DashboardViewModel Dashboard { get; }
    public TagsViewModel TagsPage { get; }
    public AlarmsViewModel Alarms { get; }
    public DataViewModel Data { get; }
    public SettingsViewModel Settings { get; }
    public LogViewModel LogPage { get; }

    public RelayCommand<string> NavigateCommand { get; }
    public RelayCommand AckAllCommand { get; }

    public string MachineName => _host.Options.MachineName;
    public bool IsSimulator => _host.Options.Plc.UseSimulator;
    public string ModeText => IsSimulator ? "MÔ PHỎNG" : "PLC THẬT";
    public string VersionText => "v" + (typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "?");

    public object CurrentPage { get => _currentPage; private set => SetProperty(ref _currentPage, value); }
    public string CurrentPageKey { get => _currentPageKey; private set => SetProperty(ref _currentPageKey, value); }
    public DateTime Now { get => _now; private set => SetProperty(ref _now, value); }
    public bool PlcConnected { get => _plcConnected; private set => SetProperty(ref _plcConnected, value); }
    public string PlcStatusText { get => _plcStatusText; private set => SetProperty(ref _plcStatusText, value); }

    public int ActiveAlarmCount
    {
        get => _activeAlarmCount;
        private set { if (SetProperty(ref _activeAlarmCount, value)) OnPropertyChanged(nameof(HasActiveAlarm)); }
    }
    public bool HasActiveAlarm => ActiveAlarmCount > 0;
    public string LatestAlarmText { get => _latestAlarmText; private set => SetProperty(ref _latestAlarmText, value); }

    private void Navigate(string? key)
    {
        CurrentPageKey = key ?? "Dashboard";
        CurrentPage = CurrentPageKey switch
        {
            "Tags" => TagsPage,
            "Alarms" => Alarms,
            "Data" => Data,
            "Settings" => Settings,
            "Log" => LogPage,
            _ => Dashboard,
        };
        if (CurrentPage is AlarmsViewModel) Alarms.Refresh();
    }

    private void Refresh()
    {
        Now = DateTime.Now;

        var ts = _host.TagService;
        PlcConnected = ts.IsConnected;
        PlcStatusText = PlcConnected
            ? $"{ts.PlcName} | quét {ts.LastScanTime.TotalMilliseconds:0} ms"
            : $"Mất kết nối: {ts.LastError ?? "đang kết nối..."}";

        foreach (var tag in Tags) tag.Refresh();

        if (_alarmsDirty)
        {
            _alarmsDirty = false;
            var current = _host.AlarmService.GetCurrent();
            ActiveAlarmCount = current.Count(a => a.IsActive);
            var latest = current.FirstOrDefault(a => a.IsActive) ?? current.FirstOrDefault();
            LatestAlarmText = latest is null
                ? "Không có alarm"
                : $"{latest.TimeOn:HH:mm:ss}  {latest.Text}" + (latest.IsActive ? "" : "  (đã hết, chờ xác nhận)");
            Alarms.Refresh();
        }

        Dashboard.Refresh(ActiveAlarmCount);
        if (CurrentPage is LogViewModel) LogPage.Refresh();
    }

    public void Stop() => _timer.Stop();
}
