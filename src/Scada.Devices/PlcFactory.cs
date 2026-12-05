using Scada.Core.Config;
using Scada.Core.Plc;
using Scada.Devices.Mitsubishi;
using Scada.Devices.Simulation;

namespace Scada.Devices;

/// <summary>Tạo đúng loại PLC theo cấu hình. Thêm hãng mới: thêm một nhánh ở đây.</summary>
public static class PlcFactory
{
    public static IPlc Create(PlcOptions options)
    {
        if (options.UseSimulator) return new SimulatorPlc(enableDemo: true);

        return options.Type.Trim().ToUpperInvariant() switch
        {
            "MITSUBISHIMC" => new MitsubishiMcPlc(options.IpAddress, options.Port, options.TimeoutMs),
            _ => throw new NotSupportedException($"Loại PLC '{options.Type}' chưa được hỗ trợ"),
        };
    }
}
