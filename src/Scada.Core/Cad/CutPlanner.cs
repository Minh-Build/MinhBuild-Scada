using System.Globalization;
using System.Text;

namespace Scada.Core.Cad;

/// <summary>Một đường cắt liền (từ lúc bật laser đến lúc tắt).</summary>
public sealed class Contour
{
    public List<CadSegment> Segments { get; } = [];
    public bool IsClosed { get; set; }
    /// <summary>Độ sâu lồng nhau: 0 = viền ngoài chi tiết, 1 = lỗ, 2 = đảo trong lỗ...</summary>
    public int Depth { get; set; }
    public bool IsHole => Depth % 2 == 1;
    public Bounds Bounds { get; set; }
    public double Length => Segments.Sum(s => s.Length);
    public Pt Start => Segments[0].Start;
    public Pt End => Segments[^1].End;

    /// <summary>Đa giác xấp xỉ (để xét lồng nhau và vẽ).</summary>
    public List<Pt> Polygon(double tol = 0.05)
    {
        var pts = new List<Pt> { Start };
        foreach (var s in Segments) pts.AddRange(s.Tessellate(tol));
        return pts;
    }
}

/// <summary>
/// Công nghệ cắt (cách gán tốc độ):
/// 1) Tốc độ cơ bản theo vật liệu/độ dày; 2) layer DXF tên "F2500" ghi đè tốc độ;
/// 3) lỗ nhỏ giảm tốc theo hệ số; 4) mỗi cung giới hạn theo gia tốc hướng tâm v = √(a·r).
/// </summary>
public sealed class CutTechnology
{
    public double BaseSpeed { get; set; } = 3000;          // mm/min
    public double MinSpeed { get; set; } = 100;            // mm/min
    public double SmallHoleDiameter { get; set; } = 10;    // mm
    public double SmallHoleFactor { get; set; } = 0.5;
    public double MaxAccel { get; set; } = 2000;           // mm/s², gia tốc hướng tâm cho phép
    public double RapidSpeed { get; set; } = 20000;        // mm/min, G00
    public string LaserOnCode { get; set; } = "M101";
    public string LaserOffCode { get; set; } = "M102";
    public bool UseLayerSpeed { get; set; } = true;

    /// <summary>Tốc độ cho một đoạn trong một đường cắt.</summary>
    public double SpeedFor(CadSegment seg, Contour contour)
    {
        double f = BaseSpeed;
        if (UseLayerSpeed && TryLayerSpeed(seg.Layer, out var layerF)) f = layerF;
        if (contour.IsHole && Math.Max(contour.Bounds.Width, contour.Bounds.Height) < SmallHoleDiameter) f *= SmallHoleFactor;
        if (seg is ArcSeg arc && MaxAccel > 0)
            f = Math.Min(f, Math.Sqrt(MaxAccel * arc.Radius) * 60);
        return Math.Round(Math.Max(MinSpeed, f), 1);
    }

    /// <summary>Layer tên dạng "F2500" hoặc "F2500_xxx" → 2500 mm/min.</summary>
    public static bool TryLayerSpeed(string layer, out double speed)
    {
        speed = 0;
        if (layer.Length < 2 || (layer[0] != 'F' && layer[0] != 'f')) return false;
        int n = 1;
        while (n < layer.Length && (char.IsDigit(layer[n]) || layer[n] == '.')) n++;
        return n > 1 && double.TryParse(layer.AsSpan(1, n - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out speed) && speed > 0;
    }
}

/// <summary>Kế hoạch cắt: các đường đã ghép, sắp thứ tự (lỗ trước, viền ngoài sau, gần nhất trước).</summary>
public sealed class CutPlan
{
    public List<Contour> Contours { get; } = [];
    public List<string> Warnings { get; } = [];
    public Bounds Bounds { get; init; }
    public int SegmentCount => Contours.Sum(c => c.Segments.Count);
    public double CutLength => Contours.Sum(c => c.Length);

    /// <summary>Ghép đoạn rời thành đường liền, xét lồng nhau, sắp thứ tự cắt.</summary>
    public static CutPlan Build(CadDrawing drawing, double joinTol = 0.01, Pt? offset = null)
    {
        var segs = drawing.Segments.Select(s => offset is { } d ? s.Offset(d) : s).ToList();
        var contours = Join(segs, joinTol);

        var bounds = Bounds.Empty;
        var polys = new List<List<Pt>>();
        foreach (var c in contours)
        {
            var poly = c.Polygon();
            polys.Add(poly);
            var b = Bounds.Empty;
            foreach (var p in poly) b = b.Add(p);
            c.Bounds = b;
            bounds = bounds.Add(new Pt(b.MinX, b.MinY)).Add(new Pt(b.MaxX, b.MaxY));
        }

        // Độ sâu = số đường kín khác chứa điểm đầu của đường này
        for (int i = 0; i < contours.Count; i++)
        {
            var probe = Mid(polys[i]);
            for (int j = 0; j < contours.Count; j++)
                if (i != j && contours[j].IsClosed && Contains(contours[j].Bounds, contours[i].Bounds) && Inside(polys[j], probe))
                    contours[i].Depth++;
        }

        // Sắp thứ tự: sâu hơn (lỗ) trước, trong cùng độ sâu chọn đường gần vị trí hiện tại nhất
        var plan = new CutPlan { Bounds = bounds };
        var pos = new Pt(0, 0);
        foreach (var group in contours.GroupBy(c => c.Depth).OrderByDescending(g => g.Key))
        {
            var left = group.ToList();
            while (left.Count > 0)
            {
                var next = left.MinBy(c => c.Start.DistanceTo(pos))!;
                left.Remove(next);
                plan.Contours.Add(next);
                pos = next.End;
            }
        }

        int open = plan.Contours.Count(c => !c.IsClosed);
        if (open > 0) plan.Warnings.Add($"{open} đường không kín (hở) — kiểm tra lại bản vẽ");
        plan.Warnings.AddRange(drawing.Warnings);
        return plan;
    }

    private static List<Contour> Join(List<CadSegment> segs, double tol)
    {
        var used = new bool[segs.Count];
        var result = new List<Contour>();
        for (int i = 0; i < segs.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var chain = new LinkedList<CadSegment>();
            chain.AddLast(segs[i]);
            if (segs[i] is ArcSeg { IsFullCircle: true })
            {
                result.Add(new Contour { IsClosed = true, Segments = { segs[i] } });
                continue;
            }
            bool grew = true;
            while (grew && !chain.Last!.Value.End.Near(chain.First!.Value.Start, tol))
            {
                grew = false;
                for (int j = 0; j < segs.Count; j++)
                {
                    if (used[j] || segs[j] is ArcSeg { IsFullCircle: true }) continue;
                    var end = chain.Last!.Value.End;
                    var head = chain.First!.Value.Start;
                    if (segs[j].Start.Near(end, tol)) { chain.AddLast(segs[j]); }
                    else if (segs[j].End.Near(end, tol)) { chain.AddLast(segs[j].Reversed()); }
                    else if (segs[j].End.Near(head, tol)) { chain.AddFirst(segs[j]); }
                    else if (segs[j].Start.Near(head, tol)) { chain.AddFirst(segs[j].Reversed()); }
                    else continue;
                    used[j] = true;
                    grew = true;
                    break;
                }
            }
            var contour = new Contour { IsClosed = chain.Last!.Value.End.Near(chain.First!.Value.Start, tol) };
            contour.Segments.AddRange(chain);
            result.Add(contour);
        }
        return result;
    }

    private static Pt Mid(List<Pt> poly) => poly.Count > 1 ? (poly[0] + poly[1]) * 0.5 : poly[0];

    private static bool Contains(Bounds outer, Bounds inner) =>
        outer.MinX <= inner.MinX && outer.MinY <= inner.MinY && outer.MaxX >= inner.MaxX && outer.MaxY >= inner.MaxY
        && (outer.Width > inner.Width || outer.Height > inner.Height);

    /// <summary>Điểm trong đa giác (tia ngang).</summary>
    private static bool Inside(List<Pt> poly, Pt p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y)
                && p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>
    /// Xuất G-code (G90 tuyệt đối, G01 thẳng, G02 cung CW / G03 cung CCW với I J tương đối từ điểm đầu, F theo từng đoạn).
    /// Tọa độ làm tròn 0.0001 mm (đơn vị lệnh nhỏ nhất của G-code control Motion CPU).
    /// </summary>
    public string ToGCode(CutTechnology tech, string title)
    {
        var sb = new StringBuilder();
        static string N(double v)
        {
            v = Math.Round(v, 4);
            if (v == 0) v = 0;   // bỏ dấu của -0
            return v.ToString("0.0###", CultureInfo.InvariantCulture);
        }
        // Định dạng theo G-code control Motion CPU: dòng đầu và dòng cuối là "%",
        // dòng chú thích ngay sau "%" là chú thích chương trình (Md.3070, 15 ký tự, chữ hoa ASCII)
        sb.AppendLine("%");
        sb.AppendLine($"({ProgramComment(title)})");
        sb.AppendLine($"(DUONG CAT {Contours.Count} DOAN {SegmentCount} DAI {N(Math.Round(CutLength, 1))} MM)");
        sb.AppendLine("G90 G17 G61.1");
        int no = 0;
        foreach (var c in Contours)
        {
            no++;
            sb.AppendLine($"(#{no} {(c.IsHole ? "LO" : "VIEN")}{(c.IsClosed ? "" : " HO")})");
            sb.AppendLine($"G00 X{N(c.Start.X)} Y{N(c.Start.Y)}");
            sb.AppendLine(tech.LaserOnCode);
            double lastF = -1;
            foreach (var s in c.Segments)
            {
                double f = tech.SpeedFor(s, c);
                string fs = Math.Abs(f - lastF) > 0.05 ? $" F{N(f)}" : "";
                lastF = f;
                if (s is ArcSeg a)
                {
                    var rel = a.Center - a.Start;
                    string g = a.IsCcw ? "G03" : "G02";
                    if (a.IsFullCircle)
                    {
                        // Vòng tròn đủ: chia 2 nửa cho chắc chắn
                        var half = a with { Sweep = a.Sweep / 2 };
                        var rel2 = a.Center - half.End;
                        sb.AppendLine($"{g} X{N(half.End.X)} Y{N(half.End.Y)} I{N(rel.X)} J{N(rel.Y)}{fs}");
                        sb.AppendLine($"{g} X{N(a.End.X)} Y{N(a.End.Y)} I{N(rel2.X)} J{N(rel2.Y)}");
                    }
                    else sb.AppendLine($"{g} X{N(a.End.X)} Y{N(a.End.Y)} I{N(rel.X)} J{N(rel.Y)}{fs}");
                }
                else sb.AppendLine($"G01 X{N(s.End.X)} Y{N(s.End.Y)}{fs}");
            }
            sb.AppendLine(tech.LaserOffCode);
        }
        sb.AppendLine("M30");
        sb.AppendLine("%");
        return sb.ToString();
    }

    /// <summary>Chú thích chương trình: ASCII chữ hoa, bỏ dấu ngoặc và đuôi file, tối đa 15 ký tự.</summary>
    public static string ProgramComment(string title)
    {
        var name = Path.GetFileNameWithoutExtension(title).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (char c in name)
        {
            if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            char u = c is 'đ' or 'Đ' ? 'D' : char.ToUpperInvariant(c);
            if (u is >= 'A' and <= 'Z' or >= '0' and <= '9') sb.Append(u);
            else if (u is ' ' or '_' or '-' or '.') sb.Append('_');
            if (sb.Length == 15) break;
        }
        return sb.Length > 0 ? sb.ToString() : "SCADA";
    }

    /// <summary>Thời gian cắt ước tính (s), chưa tính tăng/giảm tốc.</summary>
    public double EstimateSeconds(CutTechnology tech)
    {
        double t = 0;
        var pos = new Pt(0, 0);
        foreach (var c in Contours)
        {
            t += pos.DistanceTo(c.Start) / tech.RapidSpeed * 60;
            foreach (var s in c.Segments) t += s.Length / tech.SpeedFor(s, c) * 60;
            pos = c.End;
        }
        return t;
    }
}
