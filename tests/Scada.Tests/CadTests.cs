using Scada.Core.Cad;
using Xunit;

namespace Scada.Tests;

public class CadTests
{
    private static string Dxf(params string[] entities)
    {
        var body = string.Join("\n", entities);
        return $"0\nSECTION\n2\nENTITIES\n{body}\n0\nENDSEC\n0\nEOF\n";
    }

    private static string Line(double x1, double y1, double x2, double y2, string layer = "0") =>
        $"0\nLINE\n8\n{layer}\n10\n{x1}\n20\n{y1}\n11\n{x2}\n21\n{y2}";

    private static string SampleDxf()
    {
        var dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir is not null; i++, dir = Path.GetDirectoryName(dir))
        {
            var p = Path.Combine(dir, "samples", "Mau_Tam_Lien_Ket.dxf");
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException("samples/Mau_Tam_Lien_Ket.dxf");
    }

    [Fact]
    public void Bulge_SemiCircle()
    {
        var a = DxfReader.BulgeArc(new Pt(0, 0), new Pt(10, 0), 1);
        Assert.Equal(5, a.Radius, 6);
        Assert.Equal(5, a.Center.X, 6);
        Assert.Equal(0, a.Center.Y, 6);
        Assert.True(a.IsCcw);
        Assert.Equal(10, a.End.X, 6);
        Assert.Equal(0, a.End.Y, 6);
        // Cung CCW từ (0,0) đến (10,0) đi qua phía dưới
        Assert.True(a.PointAt(0.5).Y < -4.9);
    }

    [Fact]
    public void Bulge_QuarterCorner()
    {
        var a = DxfReader.BulgeArc(new Pt(290, 0), new Pt(300, 10), Math.Tan(Math.PI / 8));
        Assert.Equal(10, a.Radius, 6);
        Assert.Equal(290, a.Center.X, 6);
        Assert.Equal(10, a.Center.Y, 6);
    }

    [Fact]
    public void Lines_JoinIntoClosedSquare_EvenIfReversed()
    {
        var d = DxfReader.Read(Dxf(Line(0, 0, 10, 0), Line(10, 10, 10, 0), Line(10, 10, 0, 10), Line(0, 0, 0, 10)));
        var plan = CutPlan.Build(d);
        Assert.Single(plan.Contours);
        Assert.True(plan.Contours[0].IsClosed);
        Assert.Equal(40, plan.CutLength, 6);
        Assert.Empty(plan.Warnings);
    }

    [Fact]
    public void Sample_HolesFirst_OuterLast()
    {
        var d = DxfReader.ReadFile(SampleDxf());
        var plan = CutPlan.Build(d);
        // 4 lỗ Ø8 + lỗ Ø60 + rãnh + lỗ chữ D + viền
        Assert.Equal(8, plan.Contours.Count);
        Assert.All(plan.Contours, c => Assert.True(c.IsClosed));
        Assert.All(plan.Contours.Take(7), c => Assert.True(c.IsHole));
        Assert.Equal(0, plan.Contours[^1].Depth);
        Assert.Equal(300, plan.Bounds.Width, 3);
        Assert.Equal(200, plan.Bounds.Height, 3);
        Assert.Empty(plan.Warnings);   // TEXT bỏ qua không cảnh báo
    }

    [Fact]
    public void Speed_LayerSmallHoleAndArcLimit()
    {
        var tech = new CutTechnology { BaseSpeed = 3000, SmallHoleDiameter = 10, SmallHoleFactor = 0.5, MaxAccel = 2000 };
        var plan = CutPlan.Build(DxfReader.ReadFile(SampleDxf()));
        var small = plan.Contours.First(c => c.Bounds.Width < 9);
        Assert.Equal(1500, tech.SpeedFor(small.Segments[0], small));
        var slot = plan.Contours.First(c => c.Segments.Any(s => s.Layer.StartsWith("F2000")));
        Assert.Equal(2000, tech.SpeedFor(slot.Segments.First(s => s is LineSeg), slot));
        // Cung R8 của rãnh: √(2000·8)·60 = 7589 > 2000 → giữ 2000
        Assert.Equal(2000, tech.SpeedFor(slot.Segments.First(s => s is ArcSeg), slot));
        // Cung R1: √(2000·1)·60 = 2683 < 3000
        var tiny = new Contour { Segments = { new ArcSeg(new Pt(0, 0), 1, 0, Math.PI) }, Bounds = new Bounds(-1, 0, 1, 1) };
        Assert.Equal(2683.3, tech.SpeedFor(tiny.Segments[0], tiny), 1);
        Assert.True(CutTechnology.TryLayerSpeed("F2500_xyz", out var f) && f == 2500);
        Assert.False(CutTechnology.TryLayerSpeed("FRAME", out _));
    }

    [Fact]
    public void GCode_RoundTrip_SameGeometry()
    {
        var tech = new CutTechnology();
        var plan = CutPlan.Build(DxfReader.ReadFile(SampleDxf()), offset: new Pt(10, 10));
        var code = plan.ToGCode(tech, "test");
        Assert.Contains("G61.1", code);
        Assert.Contains("G03", code);
        var lines = code.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("%", lines[0]);
        Assert.Equal("(TEST)", lines[1]);
        Assert.Equal("M30", lines[^2]);
        Assert.Equal("%", lines[^1]);
        Assert.All(lines, l => Assert.True(l == "%" || l[0] is '(' || char.IsUpper(l[0]), l));
        Assert.Equal("MAU_TAM_LIEN_KE", CutPlan.ProgramComment("Mẫu tấm liên kết.dxf"));
        Assert.Equal("DO_DA_1", CutPlan.ProgramComment("Đồ đá (1).dxf").Replace("__", "_"));

        var moves = MotionSimulator.Parse(code);
        double cut = moves.Where(m => m.LaserOn).Sum(m => m.Path.Length);
        Assert.Equal(plan.CutLength, cut, 2);
        Assert.Equal(plan.SegmentCount + 5, moves.Count(m => m.LaserOn));   // 5 vòng tròn đủ chia 2 nửa
    }

    [Fact]
    public void Simulator_RunsToEnd_AtFeed()
    {
        var sim = new MotionSimulator();
        sim.Load("G90\nG00 X0 Y0\nM101\nG01 X60 Y0 F600\nG03 X60 Y20 I0 J10\nM102\nM30\n");
        Assert.Equal(60 + Math.PI * 10, sim.TotalCut, 6);
        sim.Start();
        sim.Tick(1);                       // 600 mm/min = 10 mm/s
        Assert.Equal(10, sim.Position.X, 6);
        Assert.True(sim.LaserOn);
        sim.Tick(5);
        Assert.Equal(60, sim.Position.X, 6);
        sim.Tick(60);
        Assert.Equal(MotionState.Done, sim.State);
        Assert.Equal(20, sim.Position.Y, 6);
        Assert.Equal(1, sim.Progress, 6);
        Assert.Single(sim.CutPolylines());
    }
}
