using System.IO;
using Microsoft.Extensions.Logging;
using Scada.Core.Alarms;
using Scada.Core.Config;
using Scada.Core.Devices;
using Scada.Core.History;
using Scada.Core.Security;
using Scada.Data;
using Scada.Devices;
using Scada.Devices.Simulation;
using Serilog;
using Serilog.Extensions.Logging;

namespace Scada.UI.Services;

/// <summary>
/// Khởi tạo và giữ các dịch vụ của phần mềm: cấu hình, log, tài khoản, PLC, alarm, lịch sử, nhật ký thao tác.
/// </summary>
public sealed class AppHost
{
    private PcMonitor? _pcMonitor;
    private readonly SemaphoreSlim _applyGate = new(1, 1);

    private AppHost(ScadaOptions options, List<DeviceConfig> deviceConfigs, ILoggerFactory loggerFactory,
        DeviceManager devices, AlarmService alarmService, SqliteHistoryStore store, UserService users)
    {
        Options = options;
        DeviceConfigs = deviceConfigs;
        LoggerFactory = loggerFactory;
        Devices = devices;
        AlarmService = alarmService;
        HistoryStore = store;
        Users = users;
        Audit = new AuditService(store, users);
        SystemGuides = new SystemGuideStore(SystemGuidesPath);
    }

    public static string BaseDir => AppContext.BaseDirectory;
    public static string ConfigDir => Path.Combine(BaseDir, "config");
    public static string SettingsPath => Path.Combine(ConfigDir, "appsettings.json");
    public static string DevicesPath => Path.Combine(ConfigDir, "plcs.json");
    public static string UsersPath => Path.Combine(ConfigDir, "users.json");
    public static string BackupDir => Path.Combine(ConfigDir, "backup");
    public static string SystemGuidesPath => Path.Combine(ConfigDir, "system_guides.json");

    /// <summary>Có khi SCADA đang chạy; còn sót lúc khởi động = lần trước tắt bất thường (PC-04).</summary>
    public static string RunningFlagPath => Path.Combine(ConfigDir, "running.flag");

    /// <summary>Hướng dẫn xử lý alarm hệ thống (SYS-xx, PC-xx).</summary>
    public SystemGuideStore SystemGuides { get; }

    public ScadaOptions Options { get; }

    /// <summary>Cấu hình PLC đang chạy (không sửa trực tiếp; sửa bản sao rồi ApplyDevicesAsync).</summary>
    public List<DeviceConfig> DeviceConfigs { get; private set; }
    public ILoggerFactory LoggerFactory { get; }
    public DeviceManager Devices { get; private set; }
    public AlarmService AlarmService { get; }
    public SqliteHistoryStore HistoryStore { get; }
    public UserService Users { get; }
    public AuditService Audit { get; }

    public string DataDir => Resolve(Options.DataFolder);
    public string LogDir => Resolve(Options.LogFolder);

    public static async Task<AppHost> CreateAsync()
    {
        // 1. Cấu hình chung
        Directory.CreateDirectory(ConfigDir);
        var options = JsonFile.Load<ScadaOptions>(SettingsPath);
        if (!File.Exists(SettingsPath)) JsonFile.Save(SettingsPath, options);
        options.ApplyLevelNames();

        // 2. Log
        var logDir = Resolve(options.LogFolder);
        Directory.CreateDirectory(logDir);
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(Path.Combine(logDir, "scada-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: Math.Max(1, options.LogRetentionDays),
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
        var loggerFactory = new SerilogLoggerFactory(Log.Logger, dispose: false);
        Log.Information("===== Khởi động MinhBuild SCADA v{Version} =====", typeof(AppHost).Assembly.GetName().Version);

        // 3. Cấu hình PLC
        List<DeviceConfig> configs;
        if (File.Exists(DevicesPath))
        {
            configs = JsonFile.Load<List<DeviceConfig>>(DevicesPath);
        }
        else
        {
            configs = [DemoDevice.Create()];
            JsonFile.Save(DevicesPath, configs);
            Log.Information("Chưa có plcs.json, đã tạo cấu hình PLC mẫu (mô phỏng)");
        }
        foreach (var error in DeviceValidator.ValidateAll(configs))
            Log.Warning("Lỗi cấu hình PLC: {Error}", error);

        // 4. Lịch sử, tài khoản
        var store = new SqliteHistoryStore(Path.Combine(Resolve(options.DataFolder), "history.db"));
        await store.InitializeAsync();
        // Alarm còn mở từ lần chạy trước (tắt máy / mất điện khi alarm đang xảy ra): đóng tại thời điểm khởi động.
        int closed = await store.CloseOpenAlarmsAsync(DateTime.Now);
        if (closed > 0) Log.Information("Đóng {Count} alarm còn mở từ lần chạy trước", closed);
        await store.DeleteOlderThanAsync(DateTime.Now.AddDays(-Math.Max(1, options.DataRetentionDays)));
        var users = new UserService(UsersPath, options.DefaultLevel);

        // 5. PLC + alarm
        var devices = new DeviceManager(configs, PlcFactory.Create, loggerFactory);
        var alarms = new AlarmService(devices, store, loggerFactory.CreateLogger<AlarmService>());

        var host = new AppHost(options, configs, loggerFactory, devices, alarms, store, users);
        return host;
    }

    public void Start()
    {
        Devices.Start();
        // Không lưu lịch sử giá trị tag (v0.9: không cần báo cáo tag / truy vết) → history.db chỉ chứa alarm + nhật ký.
        _ = Audit.LogSystemAsync("Khởi động", $"{DeviceConfigs.Count} trạm ({DeviceConfigs.Count(d => d.Enabled)} đang dùng)");

        // PC-04: còn cờ "đang chạy" từ lần trước = lần trước không thoát đúng cách.
        try
        {
            if (File.Exists(RunningFlagPath))
                AlarmService.SetPc(SystemAlarms.UncleanShutdown, true,
                    $"SCADA tắt bất thường lần trước (lần chạy cuối: {File.GetLastWriteTime(RunningFlagPath):dd'/'MM HH:mm})", pulse: true);
            File.WriteAllText(RunningFlagPath, DateTime.Now.ToString("O"));
        }
        catch (IOException ex) { Log.Warning(ex, "Không ghi được cờ đang chạy"); }

        _pcMonitor = new PcMonitor(this);
        _pcMonitor.Start();
    }

    /// <summary>
    /// Lưu cấu hình PLC mà không khởi động lại truyền thông: chỉ dùng cho thay đổi không ảnh hưởng truyền thông
    /// (hướng dẫn xử lý alarm). Sao lưu file cũ trước khi lưu.
    /// </summary>
    public async Task SaveDevicesAsync(List<DeviceConfig> newConfigs)
    {
        await _applyGate.WaitAsync().ConfigureAwait(false);
        try
        {
            BackupDevices();
            JsonFile.Save(DevicesPath, newConfigs);
            DeviceConfigs = newConfigs;
        }
        finally
        {
            _applyGate.Release();
        }
    }

    /// <summary>
    /// Áp dụng cấu hình PLC mới ngay (không cần khởi động lại): sao lưu file cũ, lưu file mới,
    /// dừng truyền thông cũ, chạy truyền thông mới. Alarm đang có được giữ nguyên.
    /// </summary>
    public async Task ApplyDevicesAsync(List<DeviceConfig> newConfigs)
    {
        var errors = DeviceValidator.ValidateAll(newConfigs);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));

        await _applyGate.WaitAsync().ConfigureAwait(false);
        try
        {
            BackupDevices();
            JsonFile.Save(DevicesPath, newConfigs);

            var old = Devices;
            await old.StopAsync().ConfigureAwait(false);
            var fresh = new DeviceManager(newConfigs, PlcFactory.Create, LoggerFactory);
            Devices = fresh;
            DeviceConfigs = newConfigs;
            AlarmService.Attach(fresh);
            fresh.Start();
            await old.DisposeAsync().ConfigureAwait(false);
            Log.Information("Đã áp dụng cấu hình {Count} PLC", newConfigs.Count);
        }
        finally
        {
            _applyGate.Release();
        }
    }

    /// <summary>Số bản sao lưu cấu hình giữ lại trong config\backup.</summary>
    public const int KeepBackups = 50;

    /// <summary>Sao lưu plcs.json trước khi ghi đè. Lỗi sao lưu không chặn việc lưu, chỉ báo alarm PC-08.</summary>
    private void BackupDevices()
    {
        try
        {
            Directory.CreateDirectory(BackupDir);
            if (File.Exists(DevicesPath))
                File.Copy(DevicesPath, Path.Combine(BackupDir, $"plcs_{DateTime.Now:yyyyMMdd_HHmmss}.json"), overwrite: true);
            BackupFiles.Prune(BackupDir, "plcs_*.json", KeepBackups);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error(ex, "Lỗi sao lưu cấu hình");
            AlarmService.SetPc(SystemAlarms.BackupError, true, "Lỗi sao lưu cấu hình: " + ex.Message, pulse: true);
        }
    }

    public async Task StopAsync()
    {
        _pcMonitor?.Dispose();
        await Audit.LogAsync("Thoát phần mềm", "").ConfigureAwait(false);
        await Devices.StopAsync().ConfigureAwait(false);
        await Devices.DisposeAsync().ConfigureAwait(false);
        // Alarm đang xảy ra lúc tắt: ghi thời gian kết thúc = lúc tắt SCADA.
        try { await HistoryStore.CloseOpenAlarmsAsync(DateTime.Now).ConfigureAwait(false); }
        catch (Exception ex) { Log.Error(ex, "Lỗi đóng alarm khi tắt"); }
        try { File.Delete(RunningFlagPath); } catch (IOException) { /* bỏ qua */ }
        Log.Information("===== Đã tắt phần mềm =====");
    }

    private static string Resolve(string folder) =>
        Path.IsPathRooted(folder) ? folder : Path.Combine(BaseDir, folder);
}

/// <summary>Ghi nhật ký thao tác (ai, lúc nào, làm gì) vào cơ sở dữ liệu và log.</summary>
public sealed class AuditService(IHistoryStore store, UserService users)
{
    /// <summary>Tiền tố dòng log của nhật ký thao tác (trang Log bỏ qua các dòng này).</summary>
    public const string LogPrefix = "[Nhật ký]";

    /// <summary>Thao tác của người đang dùng (hoặc "(chưa đăng nhập)").</summary>
    public Task LogAsync(string action, string detail)
    {
        var u = users.CurrentUser;
        var name = u is null ? AuditEntry.NotLoggedIn : u.DisplayName.Trim();
        return SaveAsync(new AuditEntry(DateTime.Now, u?.Username ?? "", Permissions.LevelName(users.CurrentLevel), action, detail, name));
    }

    /// <summary>Việc SCADA tự làm (khởi động, ...): người dùng = "Hệ thống".</summary>
    public Task LogSystemAsync(string action, string detail) =>
        SaveAsync(new AuditEntry(DateTime.Now, "", "—", action, detail, AuditEntry.SystemName));

    /// <summary>Đăng nhập sai: ghi tên đăng nhập đã gõ.</summary>
    public Task LogFailedLoginAsync(string typedUser, string reason) =>
        SaveAsync(new AuditEntry(DateTime.Now, typedUser.Trim(), "—", AuditEntry.FailedLogin, reason));

    private async Task SaveAsync(AuditEntry entry)
    {
        Log.Information("[Nhật ký] {User} ({Level}) {Action}: {Detail}", entry.Who, entry.Level, entry.Action, entry.Detail);
        try { await store.SaveAuditAsync(entry).ConfigureAwait(false); }
        catch (Exception ex) { Log.Error(ex, "Lỗi ghi nhật ký thao tác"); }
    }
}
