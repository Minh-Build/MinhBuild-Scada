using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Scada.UI.ViewModels;

/// <summary>
/// Trang Tổng quan: lưới thẻ trạm tự co giãn theo độ rộng màn hình.
/// Trạm có Heavy alarm / mất kết nối / Light alarm tự lên đầu. Bấm thẻ → trang Chi tiết trạm.
/// </summary>
public sealed class OverviewViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _blinkPhase;
    private int _blinkTicks;
    private string _summaryAlive = "";
    private int _heavyCount;
    private int _lightCount;
    private int _autoCount;
    private int _lostCount;

    public OverviewViewModel(MainViewModel main)
    {
        _main = main;
        OpenCommand = new RelayCommand<StationCardViewModel>(c => { if (c is not null) _main.OpenStation(c.Device); });
    }

    public ObservableCollection<StationCardViewModel> Stations { get; } = [];
    public RelayCommand<StationCardViewModel> OpenCommand { get; }

    public string SummaryAlive { get => _summaryAlive; private set => SetProperty(ref _summaryAlive, value); }
    public int HeavyCount { get => _heavyCount; private set => SetProperty(ref _heavyCount, value); }
    public int LightCount { get => _lightCount; private set => SetProperty(ref _lightCount, value); }
    public int AutoCount { get => _autoCount; private set => SetProperty(ref _autoCount, value); }
    public int LostCount { get => _lostCount; private set => SetProperty(ref _lostCount, value); }

    public void Build(IEnumerable<DeviceItemViewModel> devices)
    {
        Stations.Clear();
        int i = 0;
        foreach (var d in devices.Where(d => d.Enabled)) Stations.Add(new StationCardViewModel(d, i++));
    }

    /// <summary>Gọi mỗi 250 ms từ MainViewModel.</summary>
    public void Refresh()
    {
        if (++_blinkTicks >= 2) { _blinkTicks = 0; _blinkPhase = !_blinkPhase; } // nháy 1 Hz

        var alarms = _main.Host.AlarmService.GetCurrent();
        foreach (var s in Stations) s.Refresh(alarms, _blinkPhase);

        int alive = Stations.Count(s => s.IsAlive);
        SummaryAlive = $"{alive} / {Stations.Count}";
        LostCount = Stations.Count - alive;
        HeavyCount = Stations.Count(s => s.State == StationState.Heavy);
        LightCount = Stations.Count(s => s.IsAlive && s.HasLight);
        AutoCount = Stations.Count(s => s.State == StationState.Auto);

        // Sắp xếp: bất thường lên đầu, còn lại giữ thứ tự cấu hình
        var desired = Stations.OrderBy(s => s.Rank).ThenBy(s => s.Index).ToList();
        for (int target = 0; target < desired.Count; target++)
        {
            int current = Stations.IndexOf(desired[target]);
            if (current != target) Stations.Move(current, target);
        }
    }
}
