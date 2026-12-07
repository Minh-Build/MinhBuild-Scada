using System.Globalization;

namespace Scada.Core.Cad;

/// <summary>Một chuyển động trong chương trình G-code.</summary>
public sealed record MotionMove(CadSegment Path, double Feed, bool LaserOn, int Line);

/// <summary>Trạng thái mô phỏng Motion CPU.</summary>
public enum MotionState { Idle, Running, Paused, Done, Error }

/// <summary>
/// Mô phỏng Motion CPU chạy G-code (khi chưa có PLC/Motion thật): đọc G00/G01/G02/G03, F, M bật/tắt laser,
/// chạy theo thời gian thực với tốc độ F của từng đoạn. Chưa mô phỏng tăng/giảm tốc.
/// </summary>
public sealed class MotionSimulator
{
    private readonly object _lock = new();
    private List<MotionMove> _moves = [];
    private int _index;
    private double _done;          // mm đã đi trong đoạn hiện tại
    private double _cutDone;       // mm đã cắt (laser ON) toàn chương trình
    private Pt _pos;

    public MotionState State { get; private set; } = MotionState.Idle;
    public string? Error { get; private set; }
    public double SpeedFactor { get; set; } = 1;
    public double RapidSpeed { get; set; } = 20000;

    public Pt Position { get { lock (_lock) return _pos; } }
    public bool LaserOn { get { lock (_lock) return State == MotionState.Running && _index < _moves.Count && _moves[_index].LaserOn; } }
    public int CurrentLine { get { lock (_lock) return _index < _moves.Count ? _moves[_index].Line : 0; } }
    public double CurrentFeed { get { lock (_lock) return _index < _moves.Count ? _moves[_index].Feed : 0; } }
    public double TotalCut { get; private set; }
    public double CutDone { get { lock (_lock) return _cutDone; } }
    public double Progress => TotalCut > 0 ? Math.Min(1, CutDone / TotalCut) : 0;
    public IReadOnlyList<MotionMove> Moves => _moves;

    /// <summary>Nạp chương trình (giống "Program load request" của G-code control).</summary>
    public void Load(string gcode)
    {
        var moves = Parse(gcode, RapidSpeed);
        lock (_lock)
        {
            _moves = moves;
            _index = 0;
            _done = 0;
            _cutDone = 0;
            _pos = new Pt(0, 0);
            TotalCut = moves.Where(m => m.LaserOn).Sum(m => m.Path.Length);
            State = MotionState.Idle;
            Error = null;
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_moves.Count == 0) return;
            if (State is MotionState.Done or MotionState.Idle) { _index = 0; _done = 0; _cutDone = 0; _pos = new Pt(0, 0); }
            State = MotionState.Running;
        }
    }

    public void Pause() { lock (_lock) if (State == MotionState.Running) State = MotionState.Paused; }

    public void Stop()
    {
        lock (_lock)
        {
            State = MotionState.Idle;
            _index = 0; _done = 0; _cutDone = 0;
        }
    }

    /// <summary>Đi tiếp dt giây.</summary>
    public void Tick(double dt)
    {
        lock (_lock)
        {
            if (State != MotionState.Running) return;
            double budget = dt;
            while (budget > 0 && _index < _moves.Count)
            {
                var m = _moves[_index];
                double len = m.Path.Length;
                double speed = Math.Max(1, m.Feed * SpeedFactor) / 60;   // mm/s
                double remain = len - _done;
                double step = speed * budget;
                if (step < remain)
                {
                    _done += step;
                    if (m.LaserOn) _cutDone += step;
                    budget = 0;
                    _pos = m.Path.PointAt(len > 0 ? _done / len : 1);
                }
                else
                {
                    budget -= remain / speed;
                    if (m.LaserOn) _cutDone += remain;
                    _index++;
                    _done = 0;
                    _pos = m.Path.End;
                }
            }
            if (_index >= _moves.Count) State = MotionState.Done;
        }
    }

    /// <summary>Phần đường đã cắt (laser ON) đến vị trí hiện tại — để vẽ.</summary>
    public List<List<Pt>> CutPolylines(double tol = 0.05)
    {
        lock (_lock)
        {
            var result = new List<List<Pt>>();
            List<Pt>? current = null;
            for (int i = 0; i < _moves.Count && i <= _index; i++)
            {
                var m = _moves[i];
                if (!m.LaserOn) { current = null; continue; }
                if (current is null) { current = [m.Path.Start]; result.Add(current); }
                if (i < _index || State == MotionState.Done) current.AddRange(m.Path.Tessellate(tol));
                else
                {
                    double len = m.Path.Length;
                    double t = len > 0 ? _done / len : 0;
                    if (m.Path is ArcSeg arc) current.AddRange((arc with { Sweep = arc.Sweep * t }).Tessellate(tol));
                    else current.Add(m.Path.PointAt(t));
                }
            }
            return result;
        }
    }

    /// <summary>Đọc G-code (tập con dùng cho cắt 2D) thành danh sách chuyển động.</summary>
    public static List<MotionMove> Parse(string gcode, double rapid = 20000)
    {
        var moves = new List<MotionMove>();
        var pos = new Pt(0, 0);
        int mode = 0;
        double feed = 1000;
        bool laser = false;
        int lineNo = 0;
        foreach (var raw in gcode.Split('\n'))
        {
            lineNo++;
            string line = StripComment(raw).ToUpperInvariant();
            if (line.Length == 0) continue;
            double? x = null, y = null, i = null, j = null;
            foreach (var (letter, value) in Words(line))
            {
                switch (letter)
                {
                    case 'G':
                        int g = (int)Math.Round(value);
                        if (g is 0 or 1 or 2 or 3 && Math.Abs(value - g) < 1e-9) mode = g;
                        break;
                    case 'X': x = value; break;
                    case 'Y': y = value; break;
                    case 'I': i = value; break;
                    case 'J': j = value; break;
                    case 'F': feed = value; break;
                    case 'M':
                        if (Math.Abs(value - 101) < 1e-9 || Math.Abs(value - 3) < 1e-9) laser = true;
                        else if (Math.Abs(value - 102) < 1e-9 || Math.Abs(value - 5) < 1e-9) laser = false;
                        break;
                }
            }
            if (x is null && y is null) continue;
            var target = new Pt(x ?? pos.X, y ?? pos.Y);
            CadSegment path;
            if (mode is 2 or 3)
            {
                var center = pos + new Pt(i ?? 0, j ?? 0);
                double r = center.DistanceTo(pos);
                double a0 = Math.Atan2(pos.Y - center.Y, pos.X - center.X);
                double a1 = Math.Atan2(target.Y - center.Y, target.X - center.X);
                double sweep = a1 - a0;
                if (mode == 3) { while (sweep <= 1e-12) sweep += 2 * Math.PI; }
                else { while (sweep >= -1e-12) sweep -= 2 * Math.PI; }
                path = new ArcSeg(center, r, a0, sweep);
            }
            else path = new LineSeg(pos, target);
            if (path.Length > 1e-9) moves.Add(new MotionMove(path, mode == 0 ? rapid : feed, mode != 0 && laser, lineNo));
            pos = target;
        }
        return moves;
    }

    private static string StripComment(string s)
    {
        var sb = new System.Text.StringBuilder();
        int depth = 0;
        foreach (char c in s)
        {
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);
            else if (c == ';' && depth == 0) break;
            else if (depth == 0 && !char.IsWhiteSpace(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    private static IEnumerable<(char Letter, double Value)> Words(string line)
    {
        int k = 0;
        while (k < line.Length)
        {
            char letter = line[k++];
            if (!char.IsLetter(letter)) continue;
            int s = k;
            while (k < line.Length && (char.IsDigit(line[k]) || line[k] is '.' or '-' or '+')) k++;
            if (k > s && double.TryParse(line.AsSpan(s, k - s), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                yield return (letter, v);
        }
    }
}
