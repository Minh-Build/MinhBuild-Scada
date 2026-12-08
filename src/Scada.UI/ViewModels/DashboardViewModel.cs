using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Scada.Core.Cad;

namespace Scada.UI.ViewModels;

public enum MachineState { Offline, Stopped, Running, Warning, Error }

/// <summary>
/// Trang Chi tiết trạm (bản duyệt v0.4): chọn trạm, thông tin kết nối, mô phỏng đường cắt từ tọa độ PLC,
/// thông số, sản lượng, nút điều khiển, khu INTERFACE.
/// </summary>
public sealed class DashboardViewModel : ObservableObject
{
    private const int MaxTrail = 3000;

    private readonly MainViewModel _main;
    private readonly List<Point> _trail = [];
    private PointCollection _trailPoints = [];
    private string _model = "";
    private string _ipText = "";
    private bool _isAlive;
    private bool _pulse;
    private bool _hasPath;
    private double _headX;
    private double _headY;
    private string _posText = "";
    private double _areaWidth = 600;
    private double _areaHeight = 400;
    private StationCardViewModel? _card;

    public DashboardViewModel(MainViewModel main)
    {
        _main = main;
        Interface = new InterfaceViewModel(main);
        // Cho phép bấm nút khác trong lúc một nút đang gửi xung: không làm mờ cả cụm nút
        PressCommand = new AsyncRelayCommand<TagItemViewModel>(t => t is null || Device is null ? Task.CompletedTask : _main.PressAsync(Device, t),
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
        ClearPathCommand = new RelayCommand(() => { _trail.Clear(); TrailPoints = []; });
        Job = new CutJobViewModel(() => AreaHeight, SetSimHead);
    }

    /// <summary>Bản vẽ DXF + mô phỏng Motion CPU.</summary>
    public CutJobViewModel Job { get; }

    /// <summary>Mô phỏng đặt vị trí đầu cắt (null = trả lại cho tọa độ PLC).</summary>
    private void SetSimHead(Pt? p)
    {
        if (p is { } v) SetHead(v.X, v.Y);
    }

    /// <summary>Tọa độ máy (Y lên) → màn hình (Y xuống).</summary>
    private void SetHead(double x, double y)
    {
        HeadX = x;
        HeadY = AreaHeight - y;
        PosText = $"X {x.ToString("0.00", CultureInfo.InvariantCulture)}   Y {y.ToString("0.00", CultureInfo.InvariantCulture)}   mm";
    }

    public InterfaceViewModel Interface { get; }
    public AsyncRelayCommand<TagItemViewModel> PressCommand { get; }
    public RelayCommand ClearPathCommand { get; }

    public System.Collections.ObjectModel.ObservableCollection<DeviceItemViewModel> Devices => _main.ActiveDevices;

    /// <summary>Trạm đang xem (combo box). Đổi ở đây = đổi trạm của cả phần mềm.</summary>
    public DeviceItemViewModel? Device
    {
        get => _main.SelectedDevice;
        set { if (value is not null) _main.SelectedDevice = value; }
    }

    /// <summary>Thẻ trạm tương ứng ở Tổng quan (dùng lại số liệu vào/ra/CT/VH/hao hụt).</summary>
    public StationCardViewModel? Card { get => _card; private set => SetProperty(ref _card, value); }

    /// <summary>Thông số hiển thị: tag đọc có ShowOnDashboard, trừ các mục đã có ở phần sản lượng.</summary>
    public IReadOnlyList<TagItemViewModel> Params { get; private set; } = [];

    public string Model { get => _model; private set => SetProperty(ref _model, value); }
    public string IpText { get => _ipText; private set => SetProperty(ref _ipText, value); }
    public bool IsAlive { get => _isAlive; private set => SetProperty(ref _isAlive, value); }
    public bool Pulse { get => _pulse; private set => SetProperty(ref _pulse, value); }
    public bool HasPath { get => _hasPath; private set => SetProperty(ref _hasPath, value); }
    public double AreaWidth { get => _areaWidth; private set => SetProperty(ref _areaWidth, value); }
    public double AreaHeight { get => _areaHeight; private set => SetProperty(ref _areaHeight, value); }
    public PointCollection TrailPoints { get => _trailPoints; private set => SetProperty(ref _trailPoints, value); }
    public double HeadX { get => _headX; private set => SetProperty(ref _headX, value); }
    public double HeadY { get => _headY; private set => SetProperty(ref _headY, value); }
    public string PosText { get => _posText; private set => SetProperty(ref _posText, value); }

    public void OnDeviceChanged()
    {
        OnPropertyChanged(nameof(Device));
        _trail.Clear();
        TrailPoints = [];
        var d = Device;
        Interface.SetDevice(d);
        if (d is null) { Params = []; OnPropertyChanged(nameof(Params)); return; }

        var cfg = d.Service.Config;
        var card = cfg.Card;
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { card.InTag, card.OutTag, card.CycleTag, card.AvailabilityTag, card.ModelTag, card.AutoTag, card.PosXTag, card.PosYTag, "CycleTimeStd", "Running" };
        Params = d.Cards.Where(t => !hidden.Contains(t.Name)).ToList();
        OnPropertyChanged(nameof(Params));
        AreaWidth = cfg.Card.AreaWidthMm > 0 ? cfg.Card.AreaWidthMm : 600;
        AreaHeight = cfg.Card.AreaHeightMm > 0 ? cfg.Card.AreaHeightMm : 400;
        HasPath = d.Find(card.PosXTag) is not null && d.Find(card.PosYTag) is not null;
        Job.MaxWidth = AreaWidth;
    }

    /// <summary>Gọi mỗi 250 ms.</summary>
    public void Refresh(bool visible)
    {
        var d = Device;
        if (d is null) return;
        var svc = d.Service;
        Card = _main.Overview.Stations.FirstOrDefault(c => c.Device == d);
        // IP:Port đang dùng thật (đọc mỗi lần để đúng ngay sau khi đổi Cài đặt hoặc đổi ngôn ngữ)
        var cfgNow = svc.Config;
        IpText = cfgNow.IsSimulator ? Services.Loc.T("Det.Sim") : $"{cfgNow.IpAddress}:{cfgNow.Port}";
        IsAlive = svc.IsAlive;
        foreach (var t in d.Controls)
            t.CanPress = IsAlive && _main.Can((Scada.Core.Security.UserLevel)Math.Max(
                (int)Scada.Core.Security.Permissions.Control, (int)t.Definition.WriteLevel));
        Pulse = IsAlive && (!svc.UsesPlcHeartbeat || (DateTime.Now - svc.LastBeatTime).TotalMilliseconds < 450);
        Model = d.Find(svc.Config.Card.ModelTag) is { } m && (m.IsGood || m.Timestamp != default) ? m.Text : "—";

        // Vết đầu cắt: luôn thu thập (kể cả khi đang ở trang khác) để không mất đường
        if (!Job.IsActive && HasPath && IsAlive && d.Find(svc.Config.Card.PosXTag) is { IsGood: true } x && d.Find(svc.Config.Card.PosYTag) is { IsGood: true } y)
        {
            var p = new Point(x.Value, AreaHeight - y.Value);
            if (_trail.Count == 0 || (p - _trail[^1]).Length > 0.05)
            {
                // Nhảy xa (sang chi tiết mới): xóa vết cũ
                if (_trail.Count > 0 && (p - _trail[^1]).Length > Math.Max(AreaWidth, AreaHeight) * 0.5) _trail.Clear();
                _trail.Add(p);
                if (_trail.Count > MaxTrail) _trail.RemoveRange(0, _trail.Count - MaxTrail);
                if (visible)
                {
                    var pc = new PointCollection(_trail);
                    pc.Freeze();
                    TrailPoints = pc;
                }
            }
            SetHead(x.Value, y.Value);
        }

        if (visible) Interface.Refresh();
    }
}
