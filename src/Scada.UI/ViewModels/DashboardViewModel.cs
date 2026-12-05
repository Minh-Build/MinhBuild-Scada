using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Alarms;
using Scada.Core.Tags;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

public enum MachineState { Offline, Stopped, Running, Warning, Error }

/// <summary>Trang Tổng quan: trạng thái máy, sản lượng, thông số, nút điều khiển.</summary>
public sealed class DashboardViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly TagState? _running;
    private readonly TagState? _countOk;
    private readonly TagState? _countNg;
    private MachineState _state = MachineState.Offline;
    private string _stateText = "MẤT KẾT NỐI";
    private string _totalText = "---";
    private string _yieldText = "---";
    private int _activeAlarms;

    public DashboardViewModel(AppHost host, IReadOnlyList<TagItemViewModel> tags)
    {
        _host = host;
        var dash = host.Options.Dashboard;
        _running = host.TagService.Find(dash.RunningTag);
        _countOk = host.TagService.Find(dash.CountOkTag);
        _countNg = host.TagService.Find(dash.CountNgTag);

        Cards = tags.Where(t => t.Definition.ShowOnDashboard && !t.Writable && !t.Definition.IsAlarm).ToList();
        Controls = tags.Where(t => t.Definition.ShowOnDashboard && t.Writable && t.IsBool).ToList();
        PulseCommand = new AsyncRelayCommand<TagItemViewModel>(PulseAsync);
    }

    public IReadOnlyList<TagItemViewModel> Cards { get; }
    public IReadOnlyList<TagItemViewModel> Controls { get; }
    public AsyncRelayCommand<TagItemViewModel> PulseCommand { get; }

    public MachineState State { get => _state; private set => SetProperty(ref _state, value); }
    public string StateText { get => _stateText; private set => SetProperty(ref _stateText, value); }
    public string TotalText { get => _totalText; private set => SetProperty(ref _totalText, value); }
    public string YieldText { get => _yieldText; private set => SetProperty(ref _yieldText, value); }
    public int ActiveAlarms { get => _activeAlarms; private set => SetProperty(ref _activeAlarms, value); }

    public void Refresh(int activeAlarmCount)
    {
        ActiveAlarms = activeAlarmCount;

        var alarms = _host.AlarmService.GetCurrent();
        bool hasError = alarms.Any(a => a.IsActive && a.Severity == AlarmSeverity.Error);
        bool hasWarning = alarms.Any(a => a.IsActive && a.Severity == AlarmSeverity.Warning);

        (State, StateText) = (_host.TagService.IsConnected, hasError, _running?.IsOn == true, hasWarning) switch
        {
            (false, _, _, _) => (MachineState.Offline, "MẤT KẾT NỐI"),
            (_, true, _, _) => (MachineState.Error, "LỖI"),
            (_, _, true, true) => (MachineState.Warning, "ĐANG CHẠY (CẢNH BÁO)"),
            (_, _, true, false) => (MachineState.Running, "ĐANG CHẠY"),
            _ => (MachineState.Stopped, "DỪNG"),
        };

        if (_countOk is { IsGood: true } ok && _countNg is { IsGood: true } ng)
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

    /// <summary>Nút nhấn: PC ghi 1, PLC tự reset về 0 sau khi xử lý.</summary>
    private async Task PulseAsync(TagItemViewModel? tag)
    {
        if (tag is null) return;
        try
        {
            await _host.TagService.WriteAsync(tag.Name, 1);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không ghi được '{tag.DisplayName}':\n{ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
