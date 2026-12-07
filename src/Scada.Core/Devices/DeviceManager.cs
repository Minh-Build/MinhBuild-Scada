using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Scada.Core.Plc;

namespace Scada.Core.Devices;

/// <summary>Quản lý nhiều PLC. Mỗi PLC chạy trên luồng riêng: 1 PLC lỗi không ảnh hưởng PLC khác.</summary>
public sealed class DeviceManager : IAsyncDisposable
{
    private readonly List<DeviceService> _devices = [];
    private readonly ILogger _log;

    public DeviceManager(IEnumerable<DeviceConfig> configs, Func<DeviceConfig, IPlc> plcFactory, ILoggerFactory? loggerFactory = null)
    {
        _log = (ILogger?)loggerFactory?.CreateLogger<DeviceManager>() ?? NullLogger.Instance;
        foreach (var config in configs)
        {
            var device = new DeviceService(config, plcFactory(config), loggerFactory?.CreateLogger<DeviceService>());
            device.Updated += (s, e) => Updated?.Invoke(s, e);
            _devices.Add(device);
        }
    }

    /// <summary>Một PLC bất kỳ có dữ liệu mới. sender = DeviceService. Gọi trên luồng nền.</summary>
    public event EventHandler? Updated;

    public IReadOnlyList<DeviceService> Devices => _devices;
    public DeviceService? Find(string id) => _devices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));

    public void Start()
    {
        foreach (var d in _devices) d.Start();
        _log.LogInformation("Bắt đầu truyền thông {Count} PLC", _devices.Count(d => d.Config.Enabled));
    }

    public async Task StopAsync()
    {
        await Task.WhenAll(_devices.Select(d => d.StopAsync())).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var d in _devices) await d.DisposeAsync().ConfigureAwait(false);
    }
}
