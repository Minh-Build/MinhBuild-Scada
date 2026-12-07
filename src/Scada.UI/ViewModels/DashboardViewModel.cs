using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Tags;

namespace Scada.UI.ViewModels;

public enum MachineState { Offline, Stopped, Running, Warning, Error }

/// <summary>Trang Tổng quan của PLC đang chọn: trạng thái máy, sản lượng, thông số, nút điều khiển.</summary>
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

        (State, StateText) = (device?.IsConnected == true, hasError, running, hasWarning) switch
        {
            (false, _, _, _) => (MachineState.Offline, device?.Enabled == false ? "ĐÃ TẮT" : "MẤT KẾT NỐI"),
            (_, true, _, _) => (MachineState.Error, "LỖI"),
            (_, _, true, true) => (MachineState.Warning, "ĐANG CHẠY (CẢNH BÁO)"),
            (_, _, true, false) => (MachineState.Running, "ĐANG CHẠY"),
            _ => (MachineState.Stopped, "DỪNG"),
        };

        if (_main.FindTag(dash.CountOkTag) is { IsGood: true } ok && _main.FindTag(dash.CountNgTag) is { IsGood: true } ng)
        {
            double total = ok.Value + ng.Value;
            TotalText = total.ToString("0");
            YieldText = total > 0 ? (ok.Value / total * 100).ToString("0.0") + " %" : "---";
        }
        else
        {
            TotalText = "---";
            YieldText = "---";
        }
    }
}
