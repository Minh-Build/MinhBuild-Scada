namespace Scada.Core.Cad;

/// <summary>Điểm 2D (mm).</summary>
public readonly record struct Pt(double X, double Y)
{
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X - b.X, a.Y - b.Y);
    public static Pt operator *(Pt a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public double DistanceTo(Pt o) => (this - o).Length;
    public bool Near(Pt o, double tol) => DistanceTo(o) <= tol;
    public override string ToString() => $"({X:0.####}, {Y:0.####})";
}

/// <summary>Đoạn cắt: thẳng hoặc cung. Layer giữ lại để gán tốc độ theo layer.</summary>
public abstract record CadSegment(string Layer)
{
    public abstract Pt Start { get; }
    public abstract Pt End { get; }
    public abstract double Length { get; }
    public abstract CadSegment Reversed();

    /// <summary>Điểm tại tỉ lệ t (0..1) theo chiều dài.</summary>
    public abstract Pt PointAt(double t);

    /// <summary>Chia thành điểm để vẽ (sai lệch dây cung ≤ tol). Không gồm điểm đầu.</summary>
    public abstract IEnumerable<Pt> Tessellate(double tol);

    /// <summary>Dịch chuyển (đưa chi tiết về gốc máy).</summary>
    public abstract CadSegment Offset(Pt d);
}

public sealed record LineSeg(Pt A, Pt B, string Layer = "0") : CadSegment(Layer)
{
    public override Pt Start => A;
    public override Pt End => B;
    public override double Length => A.DistanceTo(B);
    public override CadSegment Reversed() => this with { A = B, B = A };
    public override Pt PointAt(double t) => A + (B - A) * t;
    public override IEnumerable<Pt> Tessellate(double tol) { yield return B; }
    public override CadSegment Offset(Pt d) => this with { A = A + d, B = B + d };
}

/// <summary>Cung tròn: tâm, bán kính, góc bắt đầu (rad), góc quét (rad, dương = ngược chiều kim đồng hồ).</summary>
public sealed record ArcSeg(Pt Center, double Radius, double StartAngle, double Sweep, string Layer = "0") : CadSegment(Layer)
{
    public bool IsCcw => Sweep > 0;
    public bool IsFullCircle => Math.Abs(Math.Abs(Sweep) - 2 * Math.PI) < 1e-9;
    public override Pt Start => At(StartAngle);
    public override Pt End => At(StartAngle + Sweep);
    public override double Length => Math.Abs(Sweep) * Radius;
    public override CadSegment Reversed() => this with { StartAngle = StartAngle + Sweep, Sweep = -Sweep };
    public override Pt PointAt(double t) => At(StartAngle + Sweep * t);
    public override CadSegment Offset(Pt d) => this with { Center = Center + d };

    public override IEnumerable<Pt> Tessellate(double tol)
    {
        // Góc mỗi bước sao cho sai lệch dây cung r(1-cos(a/2)) ≤ tol
        double step = Radius <= tol ? Math.PI / 4 : 2 * Math.Acos(Math.Max(-1, 1 - tol / Radius));
        int n = Math.Clamp((int)Math.Ceiling(Math.Abs(Sweep) / Math.Max(step, 1e-3)), 2, 2000);
        for (int i = 1; i <= n; i++) yield return PointAt((double)i / n);
    }

    private Pt At(double a) => new(Center.X + Radius * Math.Cos(a), Center.Y + Radius * Math.Sin(a));
}

/// <summary>Khung bao.</summary>
public readonly record struct Bounds(double MinX, double MinY, double MaxX, double MaxY)
{
    public static readonly Bounds Empty = new(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public bool IsEmpty => MinX > MaxX;
    public Bounds Add(Pt p) => new(Math.Min(MinX, p.X), Math.Min(MinY, p.Y), Math.Max(MaxX, p.X), Math.Max(MaxY, p.Y));
}
