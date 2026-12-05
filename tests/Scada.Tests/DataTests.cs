using Microsoft.Data.Sqlite;
using Scada.Core.Alarms;
using Scada.Core.Config;
using Scada.Core.Tags;
using Scada.Data;
using Scada.Devices.Simulation;

namespace Scada.Tests;

public sealed class DataTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ScadaTests_" + Guid.NewGuid().ToString("N"));

    public DataTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { /* bỏ qua */ }
    }

    [Fact]
    public void Excel_TagList_RoundTrip()
    {
        var path = Path.Combine(_dir, "tags.xlsx");
        var tags = DemoTags.Create();
        ExcelService.ExportTagList(path, tags);

        var result = ExcelService.ImportTagList(path);
        Assert.Empty(result.Errors);
        Assert.Equal(tags.Count, result.Tags.Count);

        var temp = result.Tags.Single(t => t.Name == "Temperature");
        Assert.Equal(TagDataType.Float, temp.DataType);
        Assert.Equal("°C", temp.Unit);
        Assert.True(temp.LogHistory);
        Assert.Equal(AlarmSeverity.Warning, result.Tags.Single(t => t.Name == "AlmLowPressure").AlarmSeverity);
        Assert.Equal(0.01, result.Tags.Single(t => t.Name == "CycleTime").Scale, 6);
    }

    [Fact]
    public void Excel_Import_ReportsErrors()
    {
        var path = Path.Combine(_dir, "bad.xlsx");
        ExcelService.ExportTagList(path,
        [
            new TagDefinition { Name = "A", Address = "D0" },
            new TagDefinition { Name = "A", Address = "D1" },                               // trùng tên
            new TagDefinition { Name = "B", Address = "ZZ9" },                              // sai địa chỉ
            new TagDefinition { Name = "C", Address = "M0", DataType = TagDataType.Int16 }, // sai kiểu
        ]);
        var result = ExcelService.ImportTagList(path);
        Assert.Single(result.Tags);
        Assert.Equal(3, result.Errors.Count);
    }

    [Fact]
    public async Task Sqlite_SavesAlarmsAndTagLog()
    {
        var store = new SqliteHistoryStore(Path.Combine(_dir, "history.db"));
        await store.InitializeAsync();

        var alarm = new AlarmRecord { TagName = "Door", Text = "Cửa mở", Severity = AlarmSeverity.Error, TimeOn = DateTime.Now };
        await store.SaveAlarmAsync(alarm);
        alarm.TimeOff = DateTime.Now;
        await store.SaveAlarmAsync(alarm); // cập nhật, không tạo dòng mới

        var alarms = await store.GetAlarmsAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.Single(alarms);
        Assert.NotNull(alarms[0].TimeOff);
        Assert.Equal("Cửa mở", alarms[0].Text);

        await store.SaveTagSnapshotAsync(DateTime.Now, [("Temp", 45.5), ("Count", 10)]);
        var log = await store.GetTagLogAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.Equal(2, log.Count);

        var excel = Path.Combine(_dir, "log.xlsx");
        ExcelService.ExportTagLog(excel, log);
        ExcelService.ExportAlarms(Path.Combine(_dir, "alarms.xlsx"), alarms);
        Assert.True(File.Exists(excel));
    }

    [Fact]
    public void Json_Options_RoundTrip()
    {
        var path = Path.Combine(_dir, "appsettings.json");
        var options = new ScadaOptions { MachineName = "MÁY ÉP 02" };
        options.Plc.IpAddress = "192.168.3.39";
        JsonFile.Save(path, options);

        Assert.Contains("MÁY ÉP 02", File.ReadAllText(path)); // giữ nguyên tiếng Việt
        var loaded = JsonFile.Load<ScadaOptions>(path);
        Assert.Equal("192.168.3.39", loaded.Plc.IpAddress);
    }

    [Fact]
    public void Json_DemoTags_MatchConfigFile()
    {
        // config/tags.json trong dự án phải khớp DemoTags
        var dir = AppContext.BaseDirectory;
        string? file = null;
        while (dir is not null && file is null)
        {
            var candidate = Path.Combine(dir, "config", "tags.json");
            if (File.Exists(candidate) && File.Exists(Path.Combine(dir, "MinhScada.slnx"))) file = candidate;
            dir = Path.GetDirectoryName(dir);
        }
        Assert.NotNull(file);
        var fromFile = JsonFile.Load<List<TagDefinition>>(file!);
        var demo = DemoTags.Create();
        Assert.Equal(demo.Select(t => (t.Name, t.Address, t.DataType)), fromFile.Select(t => (t.Name, t.Address, t.DataType)));
    }
}
