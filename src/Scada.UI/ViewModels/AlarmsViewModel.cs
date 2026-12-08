using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Alarms;
using Scada.Core.Security;
using Scada.Core.Tags;
using Scada.Data;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Scada.UI.ViewModels;

/// <summary>Một dòng alarm trên giao diện (tab Đang xảy ra, Lịch sử).</summary>
public sealed class AlarmItem(AlarmRecord record, string code)
{
    public AlarmRecord Record { get; } = record;
    public Guid Id => Record.Id;
    public string Source => Record.Source;
    public string Code => code.Length > 0 ? code : "—";
    public string TimeOnText => Record.TimeOn.ToString("yyyy-MM-dd HH:mm:ss");
    public string TimeOffText => Record.TimeOff?.ToString("HH:mm:ss") ?? "";
    public string OnShort => Record.TimeOn.ToString("dd'/'MM HH:mm:ss");
    public string OffShort => Record.TimeOff?.ToString("dd'/'MM HH:mm:ss") ?? "";
    public string DurationText => Record.TimeOff is { } off ? FormatDuration(off - Record.TimeOn) : "";
    public string AckText => Record.AckTime is { } t ? $"{t:HH:mm:ss} {Record.AckUser}" : "";
    public string Text => Record.Text;
    public AlarmSeverity Severity => Record.Severity;
    public string SeverityText => SeverityName(Record.Severity);
    public bool IsActive => Record.IsActive;
    public string StateText => Record.IsActive ? "Đang xảy ra" : "Đã hết";

    public static string SeverityName(AlarmSeverity severity) => Scada.Core.Devices.AlarmDefinition.SeverityName(severity);

    /// <summary>giờ:phút:giây, quá 24 giờ thì giờ cộng dồn (ví dụ 26:05:00).</summary>
    public static string FormatDuration(TimeSpan d) =>
        d < TimeSpan.Zero ? "" : $"{(int)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}";
}

/// <summary>Trang Alarm: Đang xảy ra, Lịch sử, Danh sách Alarm.</summary>
public sealed class AlarmsViewModel : ObservableObject
{
    public const string AllStations = "Tất cả trạm";
    private readonly MainViewModel _main;
    private AlarmItem? _selected;
    private DateTime _from = DateTime.Today;
    private DateTime _to = DateTime.Today;
    private string _historyStatus = "";
    private string _stationFilter = AllStations;
    private string _severityFilter = "Tất cả";
    private List<AlarmRecord> _historyAll = [];

    public AlarmsViewModel(MainViewModel main)
    {
        _main = main;
        Catalog = new AlarmCatalogViewModel(main);
        AckCommand = new RelayCommand(Ack);
        AckAllCommand = new RelayCommand(() => _main.AckAllCommand.Execute(null));
        LoadHistoryCommand = new AsyncRelayCommand(LoadHistoryAsync);
        ExportHistoryCommand = new AsyncRelayCommand(ExportHistoryAsync);
        SetSeverityCommand = new RelayCommand<string>(f => SeverityFilter = f ?? "Tất cả");
    }

    public AlarmCatalogViewModel Catalog { get; }
    public ObservableCollection<AlarmItem> Current { get; } = [];
    public int ActiveCount => Current.Count(a => a.IsActive);
    public ObservableCollection<AlarmItem> History { get; } = [];
    public ObservableCollection<string> StationFilters { get; } = [AllStations];
    public RelayCommand AckCommand { get; }
    public RelayCommand AckAllCommand { get; }
    public AsyncRelayCommand LoadHistoryCommand { get; }
    public AsyncRelayCommand ExportHistoryCommand { get; }
    public RelayCommand<string> SetSeverityCommand { get; }

    public AlarmItem? Selected { get => _selected; set => SetProperty(ref _selected, value); }
    public DateTime From { get => _from; set => SetProperty(ref _from, value); }
    public DateTime To { get => _to; set => SetProperty(ref _to, value); }
    public string HistoryStatus { get => _historyStatus; private set => SetProperty(ref _historyStatus, value); }

    public string StationFilter
    {
        get => _stationFilter;
        set { if (SetProperty(ref _stationFilter, value ?? AllStations)) ApplyHistoryFilter(); }
    }

    public string SeverityFilter
    {
        get => _severityFilter;
        set
        {
            if (!SetProperty(ref _severityFilter, value)) return;
            OnPropertyChanged(nameof(SevAll));
            OnPropertyChanged(nameof(SevHeavy));
            OnPropertyChanged(nameof(SevLight));
            ApplyHistoryFilter();
        }
    }

    public bool SevAll => SeverityFilter == "Tất cả";
    public bool SevHeavy => SeverityFilter == "Heavy";
    public bool SevLight => SeverityFilter == "Light";

    private AlarmCodeMap Codes() => new(_main.Host.DeviceConfigs);

    public void Refresh()
    {
        var selectedId = Selected?.Id;
        var codes = Codes();
        Current.Clear();
        foreach (var a in _main.Host.AlarmService.GetCurrent()) Current.Add(new AlarmItem(a, codes.CodeOf(a)));
        Selected = Current.FirstOrDefault(a => a.Id == selectedId);
        OnPropertyChanged(nameof(ActiveCount));
        Catalog.RefreshActive();
    }

    /// <summary>Mở trang Alarm: cập nhật danh sách trạm cho bộ lọc lịch sử.</summary>
    public void OnOpened()
    {
        var keep = StationFilter;
        StationFilters.Clear();
        StationFilters.Add(AllStations);
        foreach (var d in _main.Host.DeviceConfigs) StationFilters.Add(d.Name);
        StationFilters.Add(SystemAlarms.PcSourceName);
        _stationFilter = StationFilters.Contains(keep) ? keep : AllStations;
        OnPropertyChanged(nameof(StationFilter));
    }

    private void Ack()
    {
        if (Selected is not { } s || !_main.Demand(Permissions.AckAlarm, "xác nhận alarm")) return;
        _main.Host.AlarmService.Acknowledge(s.Id, _main.Users.CurrentLabel);
        _ = _main.Host.Audit.LogAsync("Xác nhận alarm", $"[{s.Source}] {s.Text}");
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            _historyAll = (await _main.Host.HistoryStore.GetAlarmsAsync(From.Date, To.Date.AddDays(1))).ToList();
            ApplyHistoryFilter();
        }
        catch (Exception ex)
        {
            HistoryStatus = "Lỗi: " + ex.Message;
        }
    }

    private IEnumerable<AlarmRecord> FilteredHistory() => _historyAll.Where(a =>
        (StationFilter == AllStations || string.Equals(a.Source, StationFilter, StringComparison.OrdinalIgnoreCase))
        && (SevAll || (SevHeavy ? a.Severity == AlarmSeverity.Error : a.Severity != AlarmSeverity.Error)));

    private void ApplyHistoryFilter()
    {
        var codes = Codes();
        History.Clear();
        foreach (var a in FilteredHistory()) History.Add(new AlarmItem(a, codes.CodeOf(a)));
        HistoryStatus = $"{History.Count} alarm";
    }

    /// <summary>Xuất đúng các dòng lịch sử đang hiện.</summary>
    private async Task ExportHistoryAsync()
    {
        if (!_main.Demand(Permissions.ExportExcel, "xuất Excel")) return;
        var dlg = new SaveFileDialog
        {
            Filter = "Excel (*.xlsx)|*.xlsx",
            FileName = $"Alarm_LichSu_{From:yyyyMMdd}-{To:yyyyMMdd}.xlsx",
        };
        if (dlg.ShowDialog() != true) return;
        var rows = History.Select(h => h.Record).ToList();
        var codes = Codes();
        try
        {
            await Task.Run(() => ExcelService.ExportAlarms(dlg.FileName, rows, codes.CodeOf));
            await _main.Host.Audit.LogAsync("Xuất lịch sử alarm", $"{rows.Count} dòng → {Path.GetFileName(dlg.FileName)}");
        }
        catch (IOException ex)
        {
            MessageBox.Show(ex.Message, "Không xuất được", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
