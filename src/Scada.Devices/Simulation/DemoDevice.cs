using Scada.Core.Devices;

namespace Scada.Devices.Simulation;

/// <summary>Cấu hình trạm mẫu chạy mô phỏng (bản đồ chuẩn StationTemplate). Dùng khi chưa có config/plcs.json.</summary>
public static class DemoDevice
{
    public static DeviceConfig Create(string id = "PLC1", string name = "Trạm 01", string process = "Mô phỏng") =>
        StationTemplate.Create(id, name, process, DeviceConfig.TypeSimulator);
}
