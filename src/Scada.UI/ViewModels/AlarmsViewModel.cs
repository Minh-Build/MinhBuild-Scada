using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Alarms;
using Scada.Core.Security;
using Scada.Core.Tags;

namespace Scada.UI.ViewModels;

/// <summary>Một dòng alarm trên giao diện.</summary>
public sealed class AlarmItem(AlarmRecord record)
{
    public AlarmRecord Record { get; } = record;
    public Guid Id => Record.Id;
    public string Source => Record.Source;
    public string TimeOnText => Record.TimeOn.ToString("yyyy-MM-dd HH:mm:ss");
    public string TimeOffText => Record.TimeOff?.ToString("HH:mm:ss") ?? "";
    public string DurationText => Record.TimeOff is { } off ? $"{(off - Record.TimeOn).TotalSeconds:0} s" : "";
    public string AckText => Record.AckTime is { } t ? $"{t:HH:mm:ss} {Record.AckUser}" : "";
    public string Text => Record.Text;
    public AlarmSeverity Severity => Record.Severity;
    public string SeverityText => SeverityName(Record.Severity);
    public bool IsActive => Record.IsActive;
    public string StateText => Record.IsActive ? "Đang xảy ra" : "Đã hết";

    public static string SeverityName(AlarmSeverity severity) => Scada.Core.Devices.AlarmDefinition.SeverityName(severity);
}

/// <summary>Trang Alarm: Đang xảy ra, Lịch sử, Danh sách Alarm.</summary>
public sealed class AlarmsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private AlarmItem? _selected;
    private DateTime _from = DateTime.Today;
    private DateTime _to = DateTime.Today;
    private string _historyStatus = "";

    public AlarmsViewModel(MainViewModel main)
    {
        _main = main;
        Catalog = new AlarmCatalogViewModel(main);
        AckCommand = new RelayCommand(Ack);
        AckAllCommand = new RelayCommand(() => _main.AckAllCommand.Execute(null));
        LoadHistoryCommand = new AsyncRelayCommand(LoadHistoryAsync);
    }

    public AlarmCatalogViewModel Catalog { get; }
    public ObservableCollection<AlarmItem> Current { get; } = [];
    public int ActiveCount => Current.Count(a => a.IsActive);
    public ObservableCollection<AlarmItem> History { get; } = [];
    public RelayCommand AckCommand { get; }
    public RelayCommand AckAllCommand { get; }
    public AsyncRelayCommand LoadHistoryCommand { get; }

    public AlarmItem? Selected { get => _selected; set => SetProperty(ref _selected, value); }
    public DateTime From { get => _from; set => SetProperty(ref _from, value); }
    public DateTime To { get => _to; set => SetProperty(ref _to, value); }
    public string HistoryStatus { get => _historyStatus; private set => SetProperty(ref _historyStatus, value); }

    public void Refresh()
    {
        var selectedId = Selected?.Id;
        Current.Clear();
        foreach (var a in _main.Host.AlarmService.GetCurrent()) Current.Add(new AlarmItem(a));
        Selected = Current.FirstOrDefault(a => a.Id == selectedId);
        OnPropertyChanged(nameof(ActiveCount));
        Catalog.RefreshActive();
    }

    private void Ack()
    {
        if (Selected is not { } s || !_main.Demand(Permissions.AckAlarm, "xác nhận alarm")) return;
        _main.Host.AlarmService.Acknowledge(s.Id, _main.Users.CurrentName);
        _ = _main.Host.Audit.LogAsync("Xác nhận alarm", $"[{s.Source}] {s.Text}");
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var list = await _main.Host.HistoryStore.GetAlarmsAsync(From.Date, To.Date.AddDays(1));
            History.Clear();
            foreach (var a in list) History.Add(new AlarmItem(a));
            HistoryStatus = $"{list.Count} alarm từ {From:dd/MM/yyyy} đến {To:dd/MM/yyyy}";
        }
        catch (Exception ex)
        {
            HistoryStatus = "Lỗi: " + ex.Message;
        }
    }
}
