using Scada.Core.Devices;
using Scada.Core.Security;
using Scada.Core.Tags;

namespace Scada.Devices.Simulation;

/// <summary>Cấu hình PLC mẫu (khớp máy demo). Dùng khi chưa có config/plcs.json.</summary>
public static class DemoDevice
{
    public static DeviceConfig Create(string id = "PLC1", string name = "Máy 01") => new()
    {
        Id = id,
        Name = name,
        Type = DeviceConfig.TypeSimulator,
        HeartbeatOffset = 0,
        ReadBit = new DataRange { Start = "B0", Length = 256, IntervalMs = 200 },
        WriteBit = new DataRange { Start = "B100", Length = 256, IntervalMs = 500 },
        ReadWord = new DataRange { Start = "W0", Length = 256, IntervalMs = 500 },
        WriteWord = new DataRange { Start = "W100", Length = 128, IntervalMs = 1000 },
        Alarm = new DataRange { Start = "W200", Length = 256, IntervalMs = 200 },
        Tags =
        [
            // Đọc Bit
            Bit(RangeKind.ReadBit, 0, "Running", "Máy đang chạy", "Trạng thái", dash: true, log: true),
            Bit(RangeKind.ReadBit, 1, "AutoMode", "Chế độ Auto", "Trạng thái", dash: true),
            Bit(RangeKind.ReadBit, 2, "DoorClosed", "Cửa an toàn đóng", "Trạng thái", dash: true),
            // Ghi Bit
            Bit(RangeKind.WriteBit, 0, "BtnStart", "START", "Điều khiển", dash: true),
            Bit(RangeKind.WriteBit, 1, "BtnStop", "STOP", "Điều khiển", dash: true),
            Bit(RangeKind.WriteBit, 2, "BtnResetCount", "Xóa bộ đếm", "Điều khiển", dash: true),
            new() { Range = RangeKind.WriteBit, Offset = 3, Name = "AutoSelect", DataType = TagDataType.Bool, Description = "Chọn Auto", Group = "Điều khiển", ButtonMode = ButtonMode.Toggle, ShowOnDashboard = true },
            // Đọc Word
            Word(0, "CountTotal", "Tổng sản phẩm", "pcs", "Sản lượng", log: true),
            Word(1, "CountOK", "Sản phẩm OK", "pcs", "Sản lượng", log: true),
            Word(2, "CountNG", "Sản phẩm NG", "pcs", "Sản lượng", log: true),
            Word(10, "CycleTime", "Cycle time", "s", "Sản lượng", log: true, scale: 0.01),
            new() { Range = RangeKind.ReadWord, Offset = 20, Name = "Temperature", DataType = TagDataType.Float, Description = "Nhiệt độ", Unit = "°C", Group = "Thông số", ShowOnDashboard = true, LogHistory = true },
            Word(30, "Pressure", "Áp suất khí", "MPa", "Thông số", log: true, scale: 0.01),
            // Ghi Word (W100 = heartbeat)
            new() { Range = RangeKind.WriteWord, Offset = 10, Name = "SpeedSet", DataType = TagDataType.Int16, Description = "Tốc độ đặt", Unit = "mm/s", Group = "Cài đặt", Min = 0, Max = 500 },
            new() { Range = RangeKind.WriteWord, Offset = 12, Name = "TempSet", DataType = TagDataType.Float, Description = "Nhiệt độ đặt", Unit = "°C", Group = "Cài đặt", Min = 20, Max = 90, WriteLevel = UserLevel.Engineer },
        ],
        Alarms =
        [
            new() { No = 0, Text = "Dừng khẩn cấp", Severity = AlarmSeverity.Error },
            new() { No = 1, Text = "Áp suất khí thấp", Severity = AlarmSeverity.Warning },
            new() { No = 2, Text = "Cửa an toàn mở", Severity = AlarmSeverity.Error },
            new() { No = 3, Text = "Lỗi servo trục X", Severity = AlarmSeverity.Error },
            new() { No = 4, Text = "Nhiệt độ vượt ngưỡng", Severity = AlarmSeverity.Warning },
        ],
    };

    private static TagDefinition Bit(RangeKind range, int offset, string name, string desc, string group, bool dash = false, bool log = false) =>
        new() { Range = range, Offset = offset, Name = name, DataType = TagDataType.Bool, Description = desc, Group = group, ShowOnDashboard = dash, LogHistory = log };

    private static TagDefinition Word(int offset, string name, string desc, string unit, string group, bool log = false, double scale = 1) =>
        new() { Range = RangeKind.ReadWord, Offset = offset, Name = name, DataType = TagDataType.Int16, Description = desc, Unit = unit, Group = group, Scale = scale, ShowOnDashboard = true, LogHistory = log };
}
