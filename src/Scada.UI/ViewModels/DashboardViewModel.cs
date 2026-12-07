using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Tags;

namespace Scada.UI.ViewModels;

public enum MachineState { Offline, Stopped, Running, Warning, Error }

/// <summary>Trang Chi tiết trạm (PLC đang chọn): trạng thái máy, sản lượng, thông số, nút điều khiển.</summary>
public sealed class DashboardViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private MachineState _state = MachineState.Offline;
    private string _stateText = "MẤT KẾT NỐI";
    private string _totalText = "---";
    private string _yieldText = "---";
    private int _activeAlarms;

    public DashboardViewModel(MainViewModel main)
    {
        _main = main;
        PressCommand = new AsyncRelayCommand<TagItemViewModel>(t => t is null || Device is null ? Task.CompletedTask : _main.PressAsync(Device, t));
    }

    public DeviceItemViewModel? Device => _main.SelectedDevice;
    public AsyncRelayCommand<TagItemViewModel> PressCommand { get; }

    public MachineState State { get => _state; private set => SetProperty(ref _state, value); }
    public string StateText { get => _stateText; private set => SetProperty(ref _stateText, value); }
    public string TotalText { get => _totalText; private set => SetProperty(ref _totalText, value); }
    public string YieldText { get => _yieldText; private set => SetProperty(ref _yieldText, value); }
    public int ActiveAlarms { get => _activeAlarms; private set => SetProperty(ref _activeAlarms, value); }

    public void OnDeviceChanged() => OnPropertyChanged(nameof(Device));

    public void Refresh()
    {
        var device = Device;
        var dash = _main.Host.Options.Dashboard;
        var alarms = _main.Host.AlarmService.GetCurrent().Where(a => device is not null && a.Source == device.Name).ToList();
        ActiveAlarms = alarms.Count(a => a.IsActive);
        bool hasError = alarms.Any(a => a.IsActive && a.Severity == AlarmSeverity.Error);
        bool hasWarning = alarms.Any(a => a.IsActive && a.Severity == AlarmSeverity.Warning);
        bool running = _main.FindTag(dash.RunningTag)?.IsOn == true;

        (State, StateText) = (device?.Service.IsAlive == true, hasError, running, hasWarning) switch
        {
            (false, _, _, _) => (MachineState.Offline, device?.Enabled == false ? "ĐÃ TẮT" : "MẤT KẾT NỐI"),
            (_, true, _, _) => (MachineState.Error, "LỖI"),
            (_, _, true, true) => (MachineState.Warning, "ĐANG CHẠY (CẢNH BÁO)"),
            (_, _, true, false) => (MachineState.Running, "ĐANG CHẠY"),
            _ => (MachineState.Stopped, "DỪNG"),
        };

        var card = device?.Service.Config.Card;
        if (card is not null && _main.FindTag(card.InTag) is { IsGood: true } inTag && _main.FindTag(card.OutTag) is { IsGood: true } outTag)
        {
            TotalText = inTag.Value.ToString("N0");
            YieldText = inTag.Value > 0 ? (outTag.Value / inTag.Value * 100).ToString("0.0") + " %" : "---";
        }
        else
        {
            TotalText = "---";
            YieldText = "---";
        }
    }
}
