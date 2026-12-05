using System.IO;
using Microsoft.Extensions.Logging;
using Scada.Core.Alarms;
using Scada.Core.Config;
using Scada.Core.History;
using Scada.Core.Plc;
using Scada.Core.Tags;
using Scada.Data;
using Scada.Devices;
using Scada.Devices.Simulation;
using Serilog;
using Serilog.Extensions.Logging;

namespace Scada.UI.Services;

/// <summary>
/// Khởi tạo và giữ các dịch vụ của phần mềm (cấu hình, log, PLC, tag, alarm, lịch sử).
/// </summary>
public sealed class AppHost
{
    private HistoryRecorder? _recorder;

    private AppHost(ScadaOptions options, List<TagDefinition> tagDefinitions, InMemoryLogSink logSink,
        ILoggerFactory loggerFactory, IPlc plc, TagService tagService, AlarmService alarmService, SqliteHistoryStore store)
    {
        Options = options;
        TagDefinitions = tagDefinitions;
        LogSink = logSink;
        LoggerFactory = loggerFactory;
        Plc = plc;
        TagService = tagService;
        AlarmService = alarmService;
        HistoryStore = store;
    }

    public static string BaseDir => AppContext.BaseDirectory;
    public static string ConfigDir => Path.Combine(BaseDir, "config");
    public static string SettingsPath => Path.Combine(ConfigDir, "appsettings.json");
    public static string TagsPath => Path.Combine(ConfigDir, "tags.json");

    public ScadaOptions Options { get; }
    public List<TagDefinition> TagDefinitions { get; }
    public InMemoryLogSink LogSink { get; }
    public ILoggerFactory LoggerFactory { get; }
    public IPlc Plc { get; }
    public TagService TagService { get; }
    public AlarmService AlarmService { get; }
    public SqliteHistoryStore HistoryStore { get; }

    public string DataDir => Resolve(Options.DataFolder);
    public string LogDir => Resolve(Options.LogFolder);

    public static async Task<AppHost> CreateAsync()
    {
        // 1. Cấu hình
        Directory.CreateDirectory(ConfigDir);
        var options = JsonFile.Load<ScadaOptions>(SettingsPath);
        if (!File.Exists(SettingsPath)) JsonFile.Save(SettingsPath, options);

        // 2. Log
        var logSink = new InMemoryLogSink();
        var logDir = Resolve(options.LogFolder);
        Directory.CreateDirectory(logDir);
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(Path.Combine(logDir, "scada-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: Math.Max(1, options.LogRetentionDays),
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .WriteTo.Sink(logSink, Serilog.Events.LogEventLevel.Information)
            .CreateLogger();
        var loggerFactory = new SerilogLoggerFactory(Log.Logger, dispose: false);
        Log.Information("===== Khởi động MinhBuild SCADA v{Version} =====", typeof(AppHost).Assembly.GetName().Version);

        // 3. Danh sách tag
        List<TagDefinition> tags;
        if (File.Exists(TagsPath))
        {
            tags = JsonFile.Load<List<TagDefinition>>(TagsPath);
        }
        else
        {
            tags = DemoTags.Create();
            JsonFile.Save(TagsPath, tags);
            Log.Information("Chưa có tags.json, đã tạo danh sách tag mẫu");
        }

        // 4. Lịch sử
        var store = new SqliteHistoryStore(Path.Combine(Resolve(options.DataFolder), "history.db"));
        await store.InitializeAsync();
        await store.DeleteOlderThanAsync(DateTime.Now.AddDays(-Math.Max(1, options.DataRetentionDays)));

        // 5. PLC, tag, alarm
        var plc = PlcFactory.Create(options.Plc);
        var tagService = new TagService(plc, tags, options.Plc, options.PollIntervalMs, loggerFactory.CreateLogger<TagService>());
        var alarmService = new AlarmService(tagService, store, loggerFactory.CreateLogger<AlarmService>());

        var host = new AppHost(options, tags, logSink, loggerFactory, plc, tagService, alarmService, store);
        host._recorder = new HistoryRecorder(tagService, store, options.TagLogIntervalSec, loggerFactory.CreateLogger<HistoryRecorder>());
        return host;
    }

    public void Start()
    {
        TagService.Start();
        _recorder?.Start();
        Log.Information("Đã bắt đầu đọc {Plc}", Plc.Name);
    }

    public async Task StopAsync()
    {
        if (_recorder is not null) await _recorder.DisposeAsync().ConfigureAwait(false);
        await TagService.DisposeAsync().ConfigureAwait(false);
        Log.Information("===== Đã tắt phần mềm =====");
    }

    private static string Resolve(string folder) =>
        Path.IsPathRooted(folder) ? folder : Path.Combine(BaseDir, folder);
}
