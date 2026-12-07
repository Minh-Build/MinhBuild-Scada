using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Scada.Core.Cad;
using Scada.UI.Services;

namespace Scada.UI.ViewModels;

/// <summary>
/// Bản vẽ cắt trên trang Chi tiết trạm: mở DXF → vẽ đúng hình như CAD → xuất G-code → mô phỏng Motion CPU chạy G-code.
/// Tọa độ máy: gốc ở góc dưới-trái, Y hướng lên (như CAD); khi vẽ lên màn hình thì lật Y.
/// </summary>
public sealed class CutJobViewModel : ObservableObject
{
    /// <summary>Lề đặt chi tiết so với gốc máy (mm).</summary>
    public const double PartMargin = 10;

    private readonly Func<double> _areaHeight;
    private readonly Action<Pt?> _setHead;
    private readonly DispatcherTimer _timer;
    private DateTime _lastTick;
    private CutPlan? _plan;
    private string _gcode = "";
    private string _fileName = "";
    private string _info = "";
    private string _warning = "";
    private string _status = "";
    private double _progress;
    private Geometry _outline = Geometry.Empty;
    private Geometry _pierces = Geometry.Empty;
    private Geometry _cut = Geometry.Empty;
    private double _speedFactor = 1;

    public CutJobViewModel(Func<double> areaHeight, Action<Pt?> setHead)
    {
        _areaHeight = areaHeight;
        _setHead = setHead;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) => Tick();
        OpenCommand = new RelayCommand(Open);
        ExportCommand = new RelayCommand(Export, () => IsLoaded);
        RunCommand = new RelayCommand(RunPause, () => IsLoaded);
        StopCommand = new RelayCommand(Stop, () => IsLoaded);
        Status = Loc.T("Job.Idle");
    }

    public MotionSimulator Sim { get; } = new();
    public CutTechnology Technology { get; } = new();

    public RelayCommand OpenCommand { get; }
    public RelayCommand ExportCommand { get; }
    public RelayCommand RunCommand { get; }
    public RelayCommand StopCommand { get; }

    public IReadOnlyList<double> SpeedFactors { get; } = [1, 2, 5, 10];
    public double SpeedFactor { get => _speedFactor; set { if (SetProperty(ref _speedFactor, value)) Sim.SpeedFactor = value; } }

    public bool IsLoaded => _plan is not null;
    public bool IsRunning => Sim.State == MotionState.Running;
    /// <summary>Mô phỏng đang giữ đầu cắt (chạy, tạm dừng hoặc đã xong).</summary>
    public bool IsActive => Sim.State is MotionState.Running or MotionState.Paused or MotionState.Done;

    public string FileName { get => _fileName; private set => SetProperty(ref _fileName, value); }
    public string Info { get => _info; private set => SetProperty(ref _info, value); }
    public string Warning { get => _warning; private set => SetProperty(ref _warning, value); }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }
    public string GCode => _gcode;

    /// <summary>Hình bản vẽ (đường + cung thật, tọa độ màn hình).</summary>
    public Geometry Outline { get => _outline; private set => SetProperty(ref _outline, value); }
    /// <summary>Điểm xuyên (bắt đầu mỗi đường cắt).</summary>
    public Geometry Pierces { get => _pierces; private set => SetProperty(ref _pierces, value); }
    /// <summary>Phần đã cắt.</summary>
    public Geometry Cut { get => _cut; private set => SetProperty(ref _cut, value); }

    private void Open()
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples");
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("Job.Open"),
            Filter = "DXF (*.dxf)|*.dxf",
            InitialDirectory = Directory.Exists(samples) ? samples : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog() != true) return;
        try { Load(dlg.FileName); }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.F("Job.LoadFail", ex.Message), "DXF", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void Load(string path)
    {
        Stop();
        var drawing = DxfReader.ReadFile(path);
        if (drawing.Segments.Count == 0) throw new InvalidDataException(Loc.T("Job.Empty"));
        var b = drawing.GetBounds();
        // Đưa chi tiết về sát gốc máy, cách lề PartMargin
        var plan = CutPlan.Build(drawing, 0.01, new Pt(PartMargin - b.MinX, PartMargin - b.MinY));
        _plan = plan;
        _gcode = plan.ToGCode(Technology, Path.GetFileName(path));
        Sim.RapidSpeed = Technology.RapidSpeed;
        Sim.Load(_gcode);

        FileName = Path.GetFileName(path);
        var t = TimeSpan.FromSeconds(plan.EstimateSeconds(Technology));
        Info = Loc.F("Job.Info", plan.Contours.Count, plan.SegmentCount,
            plan.CutLength.ToString("0", CultureInfo.InvariantCulture),
            b.Width.ToString("0.#", CultureInfo.InvariantCulture), b.Height.ToString("0.#", CultureInfo.InvariantCulture),
            $"{(int)t.TotalMinutes}:{t.Seconds:00}");
        var warn = new List<string>(plan.Warnings);
        double h = _areaHeight();
        if (b.Width + PartMargin > MaxWidth || b.Height + PartMargin > h) warn.Add(Loc.T("Job.TooBig"));
        Warning = string.Join(" · ", warn);

        Outline = BuildOutline(plan, h);
        Pierces = BuildPierces(plan, h);
        Cut = Geometry.Empty;
        Progress = 0;
        Status = Loc.T("Job.Ready");
        Changed();
    }

    /// <summary>Chiều rộng vùng làm việc (để cảnh báo chi tiết quá khổ).</summary>
    public double MaxWidth { get; set; } = 600;

    private void Export()
    {
        if (_plan is null) return;
        var dlg = new SaveFileDialog
        {
            Title = Loc.T("Job.Export"),
            Filter = "G-code Motion CPU (*.gcd)|*.gcd|NC (*.nc)|*.nc",
            FileName = "O001.gcd",
        };
        if (dlg.ShowDialog() != true) return;
        // Motion CPU đọc file ASCII; dùng CRLF
        File.WriteAllText(dlg.FileName, _gcode.Replace("\r\n", "\n").Replace("\n", "\r\n"), Encoding.ASCII);
        Status = Loc.F("Job.Saved", Path.GetFileName(dlg.FileName));
    }

    private void RunPause()
    {
        if (Sim.State == MotionState.Running)
        {
            Sim.Pause();
            Status = Loc.T("Job.Paused");
        }
        else
        {
            if (Sim.State is MotionState.Done or MotionState.Idle) Cut = Geometry.Empty;
            Sim.Start();
            _lastTick = DateTime.Now;
            _timer.Start();
        }
        Changed();
    }

    private void Stop()
    {
        _timer.Stop();
        Sim.Stop();
        Cut = Geometry.Empty;
        Progress = 0;
        if (_plan is not null) Status = Loc.T("Job.Ready");
        _setHead(null);
        Changed();
    }

    private void Tick()
    {
        var now = DateTime.Now;
        double dt = Math.Min(0.2, (now - _lastTick).TotalSeconds);
        _lastTick = now;
        Sim.Tick(dt);

        double h = _areaHeight();
        Cut = BuildPolylines(Sim.CutPolylines(), h);
        _setHead(Sim.Position);
        Progress = Sim.Progress * 100;
        if (Sim.State == MotionState.Done)
        {
            _timer.Stop();
            Status = Loc.T("Job.Done");
        }
        else if (Sim.State == MotionState.Running)
        {
            Status = Loc.F("Job.Running", Sim.CurrentLine,
                Sim.CurrentFeed.ToString("0", CultureInfo.InvariantCulture), Sim.LaserOn ? "ON" : "OFF");
        }
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsLoaded));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsActive));
        ExportCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    // ---------- Vẽ ----------

    private static Point S(Pt p, double h) => new(p.X, h - p.Y);

    /// <summary>Đường thẳng + cung tròn thật (ArcSegment), nét như CAD ở mọi mức phóng.</summary>
    public static Geometry BuildOutline(CutPlan plan, double h)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            foreach (var c in plan.Contours)
            {
                ctx.BeginFigure(S(c.Start, h), false, c.IsClosed);
                foreach (var s in c.Segments)
                {
                    if (s is ArcSeg a)
                    {
                        // Vòng tròn đủ: 2 nửa. WPF tính chiều theo trục Y xuống: sau khi lật Y,
                        // cung CCW của CAD vẫn khai báo Counterclockwise (đã kiểm chứng trên màn hình)
                        var dir = a.IsCcw ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
                        var size = new Size(a.Radius, a.Radius);
                        if (a.IsFullCircle)
                        {
                            ctx.ArcTo(S(a.PointAt(0.5), h), size, 0, false, dir, true, true);
                            ctx.ArcTo(S(a.End, h), size, 0, false, dir, true, true);
                        }
                        else ctx.ArcTo(S(a.End, h), size, 0, Math.Abs(a.Sweep) > Math.PI, dir, true, true);
                    }
                    else ctx.LineTo(S(s.End, h), true, true);
                }
            }
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildPierces(CutPlan plan, double h)
    {
        var g = new GeometryGroup();
        foreach (var c in plan.Contours) g.Children.Add(new EllipseGeometry(S(c.Start, h), 1.2, 1.2));
        g.Freeze();
        return g;
    }

    private static Geometry BuildPolylines(List<List<Pt>> lines, double h)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            foreach (var l in lines)
            {
                if (l.Count < 2) continue;
                ctx.BeginFigure(S(l[0], h), false, false);
                for (int i = 1; i < l.Count; i++) ctx.LineTo(S(l[i], h), true, true);
            }
        }
        g.Freeze();
        return g;
    }
}
