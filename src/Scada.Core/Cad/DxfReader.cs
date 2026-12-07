using System.Globalization;

namespace Scada.Core.Cad;

/// <summary>Bản vẽ đọc từ DXF: danh sách đoạn (mm) và các cảnh báo (thực thể bỏ qua).</summary>
public sealed class CadDrawing
{
    public List<CadSegment> Segments { get; } = [];
    public List<string> Warnings { get; } = [];
    public string Units { get; set; } = "mm";

    public Bounds GetBounds()
    {
        var b = Bounds.Empty;
        foreach (var s in Segments)
        {
            b = b.Add(s.Start);
            foreach (var p in s.Tessellate(0.05)) b = b.Add(p);
        }
        return b;
    }
}

/// <summary>
/// Đọc DXF dạng ASCII (AutoCAD R12 trở lên): LINE, ARC, CIRCLE, LWPOLYLINE (có bulge), POLYLINE/VERTEX.
/// Đơn vị theo $INSUNITS (inch, cm, m đổi sang mm; không khai báo = mm). Không đọc DXF nhị phân, khối INSERT, SPLINE.
/// </summary>
public static class DxfReader
{
    public static CadDrawing ReadFile(string path) => Read(File.ReadAllText(path));

    public static CadDrawing Read(string text)
    {
        if (text.StartsWith("AutoCAD Binary DXF", StringComparison.Ordinal))
            throw new InvalidDataException("DXF nhị phân chưa được hỗ trợ. Hãy lưu lại dạng DXF ASCII.");

        var pairs = Pairs(text);
        var drawing = new CadDrawing();
        double scale = 1;

        // HEADER: $INSUNITS
        for (int i = 0; i < pairs.Count - 1; i++)
        {
            if (pairs[i].Code == 9 && pairs[i].Value == "$INSUNITS" && pairs[i + 1].Code == 70)
            {
                (scale, drawing.Units) = int.TryParse(pairs[i + 1].Value, out var u) ? u switch
                {
                    1 => (25.4, "inch"),
                    5 => (10.0, "cm"),
                    6 => (1000.0, "m"),
                    _ => (1.0, "mm"),
                } : (1.0, "mm");
                break;
            }
        }

        // ENTITIES
        int start = -1;
        for (int i = 0; i < pairs.Count - 1; i++)
            if (pairs[i].Code == 0 && pairs[i].Value == "SECTION" && pairs[i + 1].Code == 2 && pairs[i + 1].Value == "ENTITIES") { start = i + 2; break; }
        if (start < 0) throw new InvalidDataException("File DXF không có phần ENTITIES");

        var skipped = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int k = start;
        while (k < pairs.Count)
        {
            if (pairs[k].Code != 0) { k++; continue; }
            string type = pairs[k].Value;
            if (type == "ENDSEC" || type == "EOF") break;

            int end = k + 1;
            while (end < pairs.Count && pairs[end].Code != 0) end++;
            var e = pairs.GetRange(k + 1, end - k - 1);

            switch (type)
            {
                case "LINE":
                    Add(drawing, new LineSeg(P(e, 10, 20, scale), P(e, 11, 21, scale), Layer(e)));
                    break;
                case "ARC":
                {
                    double a0 = D(e, 50) * Math.PI / 180, a1 = D(e, 51) * Math.PI / 180;
                    double sweep = a1 - a0;
                    while (sweep <= 0) sweep += 2 * Math.PI;
                    Add(drawing, new ArcSeg(P(e, 10, 20, scale), D(e, 40) * scale, a0, sweep, Layer(e)));
                    break;
                }
                case "CIRCLE":
                    Add(drawing, new ArcSeg(P(e, 10, 20, scale), D(e, 40) * scale, 0, 2 * Math.PI, Layer(e)));
                    break;
                case "LWPOLYLINE":
                    ReadLwPolyline(drawing, e, scale);
                    break;
                case "POLYLINE":
                {
                    // Các VERTEX nằm sau, kết thúc bằng SEQEND
                    bool closed = (I(e, 70) & 1) != 0;
                    string layer = Layer(e);
                    var verts = new List<(Pt P, double Bulge)>();
                    k = end;
                    while (k < pairs.Count && pairs[k].Code == 0 && pairs[k].Value == "VERTEX")
                    {
                        int ve = k + 1;
                        while (ve < pairs.Count && pairs[ve].Code != 0) ve++;
                        var v = pairs.GetRange(k + 1, ve - k - 1);
                        verts.Add((P(v, 10, 20, scale), D(v, 42)));
                        k = ve;
                    }
                    if (k < pairs.Count && pairs[k].Value == "SEQEND") k++;
                    AddPolyline(drawing, verts, closed, layer);
                    continue;
                }
                default:
                    skipped[type] = skipped.GetValueOrDefault(type) + 1;
                    break;
            }
            k = end;
        }

        foreach (var (name, count) in skipped)
            if (name is not ("POINT" or "TEXT" or "MTEXT" or "DIMENSION" or "HATCH" or "VIEWPORT"))
                drawing.Warnings.Add($"Bỏ qua {count} thực thể {name} (chưa hỗ trợ)");
        return drawing;
    }

    private static void ReadLwPolyline(CadDrawing drawing, List<(int Code, string Value)> e, double scale)
    {
        bool closed = (I(e, 70) & 1) != 0;
        var verts = new List<(Pt P, double Bulge)>();
        double? x = null;
        for (int i = 0; i < e.Count; i++)
        {
            switch (e[i].Code)
            {
                case 10: x = Num(e[i].Value) * scale; break;
                case 20 when x is not null:
                    verts.Add((new Pt(x.Value, Num(e[i].Value) * scale), 0));
                    x = null;
                    break;
                case 42 when verts.Count > 0:
                    verts[^1] = (verts[^1].P, Num(e[i].Value));
                    break;
            }
        }
        AddPolyline(drawing, verts, closed, Layer(e));
    }

    private static void AddPolyline(CadDrawing drawing, List<(Pt P, double Bulge)> verts, bool closed, string layer)
    {
        int n = verts.Count;
        int segs = closed ? n : n - 1;
        for (int i = 0; i < segs; i++)
        {
            var (a, bulge) = verts[i];
            var b = verts[(i + 1) % n].P;
            if (a.Near(b, 1e-9)) continue;
            Add(drawing, Math.Abs(bulge) < 1e-12 ? new LineSeg(a, b, layer) : BulgeArc(a, b, bulge, layer));
        }
    }

    /// <summary>Đổi đoạn có bulge (tan(góc quét/4)) thành cung.</summary>
    public static ArcSeg BulgeArc(Pt a, Pt b, double bulge, string layer = "0")
    {
        double sweep = 4 * Math.Atan(bulge);
        var chord = b - a;
        double c = chord.Length;
        double s = bulge * c / 2;                         // độ võng, có dấu
        double centerOffset = (c * c / 4 - s * s) / (2 * s);
        var mid = (a + b) * 0.5;
        var left = new Pt(-chord.Y / c, chord.X / c);       // pháp tuyến bên trái hướng a→b
        var center = mid + left * centerOffset;
        double radius = center.DistanceTo(a);
        double start = Math.Atan2(a.Y - center.Y, a.X - center.X);
        return new ArcSeg(center, radius, start, sweep, layer);
    }

    private static void Add(CadDrawing d, CadSegment s)
    {
        if (s.Length > 1e-6) d.Segments.Add(s);
    }

    private static List<(int Code, string Value)> Pairs(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var result = new List<(int, string)>(lines.Length / 2);
        for (int i = 0; i + 1 < lines.Length; i += 2)
        {
            if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
                throw new InvalidDataException($"DXF lỗi ở dòng {i + 1}: mã nhóm không hợp lệ");
            result.Add((code, lines[i + 1].Trim()));
        }
        return result;
    }

    private static double Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static double D(List<(int Code, string Value)> e, int code)
    {
        foreach (var (c, v) in e) if (c == code) return Num(v);
        return 0;
    }

    private static int I(List<(int Code, string Value)> e, int code)
    {
        foreach (var (c, v) in e) if (c == code && int.TryParse(v, out var n)) return n;
        return 0;
    }

    private static Pt P(List<(int Code, string Value)> e, int cx, int cy, double scale) => new(D(e, cx) * scale, D(e, cy) * scale);

    private static string Layer(List<(int Code, string Value)> e)
    {
        foreach (var (c, v) in e) if (c == 8) return v;
        return "0";
    }
}
