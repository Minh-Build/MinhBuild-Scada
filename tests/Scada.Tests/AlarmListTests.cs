using ClosedXML.Excel;
using Scada.Core.Alarms;
using Scada.Core.Devices;
using Scada.Core.Tags;
using Scada.Data;

namespace Scada.Tests;

public sealed class AlarmListTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ScadaAlarm_" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0);

    public AlarmListTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { /* bỏ qua */ } }

    private static DeviceConfig Device()
    {
        var d = TestHelpers.SmallConfig();
        d.Alarms =
        [
            new() { Code = "ES-001", No = 0, Text = "Dừng khẩn", Steps = ["Nhả nút", "Nhấn RESET"], GuideEditedBy = "a", GuideEditedVia = "SCADA" },
            new() { Code = "AIR-01", No = 1, Text = "Áp suất thấp", Severity = AlarmSeverity.Warning },
            new() { Code = "DR-01", No = 2, Text = "Cửa mở" },
        ];
        return d;
    }

    private static AlarmFileRow Row(int n, string code, string bit, string text, string sev = "Heavy", string causes = "", string steps = "") =>
        new(n, code, bit, text, sev, causes, steps);

    [Fact]
    public void Plan_AddEditDelete_KeepsUnchangedGuideStamp()
    {
        var file = new AlarmFile("T1",
        [
            Row(4, "ES-001", "0", "Dừng khẩn", steps: "1. Nhả nút\n2. Nhấn RESET"),   // không đổi (bỏ số thứ tự)
            Row(5, "AIR-01", "1", "Áp suất khí thấp", "Light"),                       // sửa nội dung
            Row(6, "GAS-01", "7", "Mất khí", "Light", "Hết bình", "Thay bình\nMở van"), // thêm
        ], []);
        var plan = AlarmImportPlanner.Plan(Device(), file, "minh", Now);

        Assert.True(plan.CanApply);
        Assert.Equal(1, plan.Count(AlarmChangeKind.Edit));
        Assert.Equal(1, plan.Count(AlarmChangeKind.Add));
        Assert.Equal("DR-01", plan.Changes.Single(c => c.Kind == AlarmChangeKind.Delete).Code);
        Assert.Equal(3, plan.Result.Count);
        var es = plan.Result.Single(a => a.Code == "ES-001");
        Assert.Equal("SCADA", es.GuideEditedVia);
        var gas = plan.Result.Single(a => a.Code == "GAS-01");
        Assert.Equal(["Thay bình", "Mở van"], gas.Steps);
        Assert.Equal("Excel", gas.GuideEditedVia);
        Assert.Equal(Now, gas.GuideEditedAt);
        Assert.Equal(AlarmSeverity.Warning, gas.Severity);
    }

    [Fact]
    public void Plan_RowErrors_BlockApply()
    {
        var file = new AlarmFile("T1",
        [
            Row(4, "ES-001", "0", "Dừng khẩn"),
            Row(5, "ES-001", "70", "Trùng"),          // mã trùng + bit ngoài dải (0–31)
            Row(6, "", "3", "Không mã"),
            Row(7, "X-1", "0", ""),                   // bit trùng + trống nội dung
            Row(8, "X-2", "4", "Sai mức", "Rất nặng"),
        ], []);
        var plan = AlarmImportPlanner.Plan(Device(), file, "minh", Now);
        Assert.False(plan.CanApply);
        var errors = plan.Changes.Where(c => c.Kind == AlarmChangeKind.Error).ToList();
        Assert.Equal(4, errors.Count);
        Assert.Contains("Mã trùng dòng 4", errors[0].Error);
        Assert.Contains("Bit 70 ngoài dải Alarm (0–31)", errors[0].Error);
        Assert.Contains("Bit trùng dòng 4", errors[2].Error);
    }

    [Fact]
    public void Plan_WrongStation_And_OldAlarmWithoutCode()
    {
        var wrong = AlarmImportPlanner.Plan(Device(), new AlarmFile("PLC9", [], []), "minh", Now);
        Assert.False(wrong.CanApply);
        Assert.Single(wrong.FileErrors);

        var d = Device();
        d.Alarms[2].Code = "";                       // alarm cũ chưa có mã → nhận theo bit
        var file = new AlarmFile("T1",
        [
            Row(4, "ES-001", "0", "Dừng khẩn", steps: "Nhả nút\nNhấn RESET"),
            Row(5, "AIR-01", "1", "Áp suất thấp", "Light"),
            Row(6, "DR-01", "2", "Cửa mở"),
        ], []);
        var plan = AlarmImportPlanner.Plan(d, file, "minh", Now);
        Assert.Single(plan.Changes);
        Assert.Equal(AlarmChangeKind.Edit, plan.Changes[0].Kind);
        Assert.Equal(0, plan.Count(AlarmChangeKind.Delete));
    }

    [Fact]
    public void Excel_RoundTrip_NoAddress()
    {
        var path = Path.Combine(_dir, "alarm.xlsx");
        var device = Device();
        device.Alarms[0].Causes = ["Nút bị nhấn", "Đứt dây"];
        AlarmListExcel.Export(path, device);

        using (var wb = new XLWorkbook(path))
        {
            var ws = wb.Worksheet(AlarmListExcel.SheetName);
            Assert.Equal("T1", ws.Cell(1, 2).GetString());
            var headers = Enumerable.Range(1, 8).Select(c => ws.Cell(3, c).GetString()).ToList();
            Assert.DoesNotContain(headers, h => h.Contains("Địa chỉ"));
        }

        var file = AlarmListExcel.Read(path);
        Assert.Empty(file.Errors);
        Assert.Equal(3, file.Rows.Count);
        var plan = AlarmImportPlanner.Plan(device, file, "minh", Now);
        Assert.False(plan.HasErrors);
        Assert.False(plan.HasChanges);
        Assert.Equal(["Nút bị nhấn", "Đứt dây"], plan.Result[0].Causes);
        Assert.Empty(DeviceValidator.Validate(Apply(device, plan)));
    }

    [Fact]
    public void Validator_DuplicateCode()
    {
        var d = Device();
        d.Alarms[1].Code = "es-001";
        Assert.Contains(DeviceValidator.Validate(d), e => e.Contains("Mã alarm"));
    }

    [Fact]
    public void History_Export_HasCodeColumn_AndHeavyLight()
    {
        var device = Device();
        var codes = new AlarmCodeMap([device]);
        var on = new DateTime(2026, 12, 8, 9, 0, 0);
        AlarmRecord[] rows =
        [
            new() { TagName = "T1/A0", Source = "Test", Text = "Dừng khẩn", Severity = AlarmSeverity.Error, TimeOn = on, TimeOff = on.AddSeconds(82) },
            new() { TagName = "T1/CONN", Source = "Test", Text = "Mất kết nối PLC", Severity = AlarmSeverity.Error, TimeOn = on },
            new() { TagName = "T1/A1", Source = "Test", Text = "Áp suất thấp", Severity = AlarmSeverity.Warning, TimeOn = on },
        ];
        Assert.Equal("ES-001", codes.CodeOf(rows[0]));
        Assert.Equal("", codes.CodeOf(rows[1]));

        var path = Path.Combine(_dir, "history.xlsx");
        ExcelService.ExportAlarms(path, rows, codes.CodeOf);
        using var wb = new XLWorkbook(path);
        var ws = wb.Worksheet("Alarm");
        Assert.Equal("Mã alarm", ws.Cell(1, 6).GetString());
        Assert.Equal("ES-001", ws.Cell(2, 6).GetString());
        Assert.Equal("Heavy", ws.Cell(2, 4).GetString());
        Assert.Equal("Light", ws.Cell(4, 4).GetString());
        Assert.Equal(82, ws.Cell(2, 3).GetDouble());
    }

    private static DeviceConfig Apply(DeviceConfig d, AlarmImportPlan plan)
    {
        var copy = d.Clone();
        copy.Alarms = plan.Result;
        return copy;
    }
}
