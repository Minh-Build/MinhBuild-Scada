using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Alarms;
using Scada.Core.Tags;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

/// <summary>Một dòng alarm trên giao diện.</summary>
public sealed class AlarmItem(AlarmRecord record)
{
    public AlarmRecord Record { get; } = record;
    public Guid Id => Record.Id;
    public string TimeOnText => Record.TimeOn.ToString("yyyy-MM-dd HH:mm:ss");
    public string TimeOffText => Record.TimeOff?.ToString("HH:mm:ss") ?? "";
    public string DurationText => Record.TimeOff is { } off ? $"{(off - Record.TimeOn).TotalSeconds:0} s" : "";
    public string AckText => Record.AckTime?.ToString("HH:mm:ss") ?? "";
    public string Text => Record.Text;
    public AlarmSeverity Severity => Record.Severity;
    public string SeverityText => Record.Severity switch
    {
        AlarmSeverity.Error => "Lỗi",
        AlarmSeverity.Warning => "Cảnh báo",
        _ => "Thông tin",
    };
    public bool IsActive => Record.IsActive;
    public string StateText => Record.IsActive ? "Đang xảy ra" : "Đã hết";
}

/// <summary>Trang Alarm: alarm hiện tại + tra cứu lịch sử.</summary>
public sealed class AlarmsViewModel : ObservableObject
{
    private readonly AppHost _host;
    private AlarmItem? _selected;
    private DateTime _from = DateTime.Today;
    private DateTime _to = DateTime.Today;
    private string _historyStatus = "";

    public AlarmsViewModel(AppHost host)
    {
        _host = host;
        AckCommand = new RelayCommand(() => { if (Selected is { } s) _host.AlarmService.Acknowledge(s.Id); });
        AckAllCommand = new RelayCommand(() => _host.AlarmService.AcknowledgeAll());
        LoadHistoryCommand = new AsyncRelayCommand(LoadHistoryAsync);
    }

    public ObservableCollection<AlarmItem> Current { get; } = [];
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
        foreach (var a in _host.AlarmService.GetCurrent()) Current.Add(new AlarmItem(a));
        Selected = Current.FirstOrDefault(a => a.Id == selectedId);
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var list = await _host.HistoryStore.GetAlarmsAsync(From.Date, To.Date.AddDays(1));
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
