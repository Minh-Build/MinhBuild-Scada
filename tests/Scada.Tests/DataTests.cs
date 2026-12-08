using Microsoft.Data.Sqlite;
using Scada.Core.Alarms;
using Scada.Core.Config;
using Scada.Core.Devices;
using Scada.Core.History;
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
    public void Backup_Prune_KeepsNewest()
    {
        var dir = Path.Combine(_dir, "backup");
        Directory.CreateDirectory(dir);
        for (int i = 0; i < 55; i++) File.WriteAllText(Path.Combine(dir, $"plcs_202612{(i / 24) + 1:00}_{i % 24:00}0000.json"), "{}");
        File.WriteAllText(Path.Combine(dir, "khac.txt"), "");
        Assert.Equal(5, BackupFiles.Prune(dir, "plcs_*.json", 50));
        Assert.Equal(50, Directory.GetFiles(dir, "plcs_*.json").Length);
        Assert.False(File.Exists(Path.Combine(dir, "plcs_20261201_000000.json")));   // bản cũ nhất bị xóa
        Assert.True(File.Exists(Path.Combine(dir, "plcs_20261203_060000.json")));    // bản mới nhất còn
        Assert.True(File.Exists(Path.Combine(dir, "khac.txt")));
    }

    [Fact]
    public async Task Sqlite_CloseOpenAlarms_OnRestart()
    {
        var store = new SqliteHistoryStore(Path.Combine(_dir, "open.db"));
        await store.InitializeAsync();
        var on = DateTime.Now.AddMinutes(-5);
        await store.SaveAlarmAsync(new AlarmRecord { TagName = "PLC1/CONN", Source = "Trạm 01", Text = "Mất kết nối", TimeOn = on });
        await store.SaveAlarmAsync(new AlarmRecord { TagName = "PLC1/A1", Source = "Trạm 01", Text = "Đã hết", TimeOn = on, TimeOff = on.AddMinutes(1) });

        var closeTime = DateTime.Now;
        Assert.Equal(1, await store.CloseOpenAlarmsAsync(closeTime));
        var all = await store.GetAlarmsAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.All(all, a => Assert.NotNull(a.TimeOff));
        Assert.Equal(0, await store.CloseOpenAlarmsAsync(DateTime.Now));
    }

    [Fact]
    public async Task Sqlite_AlarmsTagLogAudit()
    {
        var store = new SqliteHistoryStore(Path.Combine(_dir, "history.db"));
        await store.InitializeAsync();
        await store.InitializeAsync(); // chạy lại không lỗi (nâng cấp cột)

        var alarm = new AlarmRecord { TagName = "PLC1/A2", Source = "Máy 01", Text = "Cửa mở", Severity = AlarmSeverity.Error, TimeOn = DateTime.Now };
        await store.SaveAlarmAsync(alarm);
        alarm.TimeOff = DateTime.Now;
        alarm.AckTime = DateTime.Now;
        alarm.AckUser = "minh";
        await store.SaveAlarmAsync(alarm);

        var alarms = await store.GetAlarmsAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.Single(alarms);
        Assert.Equal("Máy 01", alarms[0].Source);
        Assert.Equal("minh", alarms[0].AckUser);

        await store.SaveTagSnapshotAsync(DateTime.Now, [("PLC1.Temp", 45.5), ("PLC1.Count", 10)]);
        var log = await store.GetTagLogAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.Equal(2, log.Count);

        await store.SaveAuditAsync(new AuditEntry(DateTime.Now, "admin", "Quản trị", "Đổi cài đặt", "Dải Đọc Word: W0 → W100"));
        var audit = await store.GetAuditAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.Single(audit);
        Assert.Equal("Đổi cài đặt", audit[0].Action);
        Assert.Equal("admin", audit[0].Who);

        await store.SaveAuditAsync(new AuditEntry(DateTime.Now.AddSeconds(1), "minh.nv", "Cấp 2", "Lưu cài đặt", "", "Nguyễn Văn Minh"));
        audit = await store.GetAuditAsync(DateTime.Today, DateTime.Today.AddDays(1));
        Assert.Equal("Nguyễn Văn Minh (minh.nv)", audit[0].Who);
        Assert.Equal("Nguyễn Văn Minh", audit[0].Name);

        ExcelService.ExportTagLog(Path.Combine(_dir, "log.xlsx"), log);
        ExcelService.ExportAlarms(Path.Combine(_dir, "alarms.xlsx"), alarms);
        ExcelService.ExportAudit(Path.Combine(_dir, "audit.xlsx"), audit);
    }

    [Theory]
    [InlineData("minh.nv", "Nguyễn Văn Minh", "Lưu", "", "Nguyễn Văn Minh (minh.nv)")]
    [InlineData("admin", "", "Lưu", "", "admin")]
    [InlineData("admin", "Admin", "Lưu", "", "admin")]
    [InlineData("", "Hệ thống", "Khởi động", "", "Hệ thống")]
    [InlineData("", "(chưa đăng nhập)", "Nhấn nút", "", "(chưa đăng nhập)")]
    [InlineData("minh.nv", "", AuditEntry.FailedLogin, "Sai tên đăng nhập hoặc mật khẩu", "minh.nv (sai mật khẩu)")]
    [InlineData("lan", "", AuditEntry.FailedLogin, "Tài khoản đã bị khóa", "lan (tài khoản khóa)")]
    [InlineData("(không đăng nhập)", "", "Nhấn nút", "", "(không đăng nhập)")]
    public void Audit_WhoColumn(string user, string name, string action, string detail, string expected) =>
        Assert.Equal(expected, new AuditEntry(DateTime.Now, user, "", action, detail, name).Who);

    [Fact]
    public async Task Sqlite_UpgradesOldDatabase()
    {
        var path = Path.Combine(_dir, "old.db");
        await using (var conn = new SqliteConnection($"Data Source={path}"))
        {
            await conn.OpenAsync();
            var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE alarms (id TEXT PRIMARY KEY, tag TEXT NOT NULL, text TEXT NOT NULL, severity TEXT NOT NULL, time_on TEXT NOT NULL, time_off TEXT NULL, ack_time TEXT NULL);";
            await cmd.ExecuteNonQueryAsync();
        }
        var store = new SqliteHistoryStore(path);
        await store.InitializeAsync();
        await store.SaveAlarmAsync(new AlarmRecord { TagName = "x", Source = "S", Text = "t", TimeOn = DateTime.Now });
        Assert.Single(await store.GetAlarmsAsync(DateTime.Today, DateTime.Today.AddDays(1)));
    }

    [Fact]
    public void Json_DeviceConfig_RoundTrip()
    {
        var path = Path.Combine(_dir, "plcs.json");
        JsonFile.Save(path, new List<DeviceConfig> { DemoDevice.Create() });
        Assert.Contains("Dừng khẩn cấp", File.ReadAllText(path));
        Assert.Contains("\"ReadWord\"", File.ReadAllText(path));
        var loaded = JsonFile.Load<List<DeviceConfig>>(path);
        Assert.Single(loaded);
        Assert.Equal(DemoDevice.Create().Tags.Count, loaded[0].Tags.Count);
        Assert.Empty(DeviceValidator.Validate(loaded[0]));
    }

    [Fact]
    public void Json_Options_IgnoresOldFields()
    {
        var path = Path.Combine(_dir, "appsettings.json");
        File.WriteAllText(path, """{ "MachineName": "MÁY ÉP 02", "Plc": { "IpAddress": "1.2.3.4" }, "PollIntervalMs": 200 }""");
        var loaded = JsonFile.Load<ScadaOptions>(path);
        Assert.Equal("MÁY ÉP 02", loaded.MachineName);
        Assert.Equal(Scada.Core.Security.UserLevel.Operator, loaded.DefaultLevel);
    }
}
