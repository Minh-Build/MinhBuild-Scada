using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Devices.Mitsubishi;
using Scada.Devices.Simulation;

namespace Scada.Devices;

/// <summary>Tạo đúng loại PLC theo cấu hình. Thêm hãng mới: thêm một nhánh ở đây.</summary>
public static class PlcFactory
{
    public static IPlc Create(DeviceConfig config) => config.Type.Trim().ToUpperInvariant() switch
    {
        "SIMULATOR" => new SimulatorPlc(config),
        "MITSUBISHIMC" => new MitsubishiMcPlc(config.IpAddress, config.Port, config.TimeoutMs),
        _ => throw new NotSupportedException($"Loại PLC '{config.Type}' chưa được hỗ trợ"),
    };

    /// <summary>Các loại PLC hiển thị trong cài đặt.</summary>
    public static IReadOnlyList<string> Types { get; } = [DeviceConfig.TypeSimulator, DeviceConfig.TypeMitsubishiMc];
}
