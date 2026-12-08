using Scada.Core.Security;
using Scada.Core.Tags;

namespace Scada.Core.Devices;

/// <summary>
/// Bản đồ giao tiếp PC ↔ PLC chuẩn cho mỗi trạm (khớp chương trình PLC mẫu "PC_Interface").
/// Mọi trạm dùng chung bản đồ này, chỉ khác IP/port và địa chỉ đầu dải.
///
///   Đọc Bit  B0…   : B0 Running, B1 AutoMode, B2 WaitIn, B3 WaitOut
///   Ghi Bit  B100… : B100 Start, B101 Stop, B102 Reset lỗi, B103 Chọn Auto (bật/tắt), B104 Xóa bộ đếm
///   Đọc Bit  B4 Laser ON, B5 Xylanh kẹp, B6 Cửa an toàn (mẫu trạm Laser)
///   Đọc Word W0…   : W0 heartbeat PLC, W2–W3 số vào, W4–W5 số ra, W6 CT, W7 CT chuẩn, W8 tỉ lệ vận hành, W10–W19 model,
///                    W20–W23 tọa độ X/Y (Int32 ×0.01 mm), W24 tần số, W25 công suất, W26 số lần cắt, W27 áp suất khí
///   Ghi Word W101 công suất đặt, W102 tần số đặt, W103 số chương trình
///   Ghi Word W100… : W100 heartbeat PC
///   Alarm    W200… : 16 alarm/word; Error = Heavy (máy dừng), Warning = Light (máy vẫn chạy)
/// </summary>
public static class StationTemplate
{
    public static DeviceConfig Create(string id, string name, string process,
        string type = DeviceConfig.TypeMitsubishiMc, string ip = "192.168.3.11", int port = 5000) => new()
    {
        Id = id,
        Name = name,
        Process = process,
        Type = type,
        IpAddress = ip,
        Port = port,
        HeartbeatOffset = 0,
        PlcHeartbeatOffset = 0,
        PlcHeartbeatTimeoutMs = 3000,
        ReadBit = new DataRange { Start = "B0", Length = 64, IntervalMs = 200 },
        WriteBit = new DataRange { Start = "B100", Length = 64, IntervalMs = 500 },
        ReadWord = new DataRange { Start = "W0", Length = 64, IntervalMs = 200 },
        WriteWord = new DataRange { Start = "W100", Length = 32, IntervalMs = 1000 },
        Alarm = new DataRange { Start = "W200", Length = 64, IntervalMs = 200 },
        Tags =
        [
            // Đọc Bit (PLC → PC)
            Bit(RangeKind.ReadBit, 0, "Running", "Máy đang chạy", "Trạng thái", dash: true, log: true),
            Bit(RangeKind.ReadBit, 1, "AutoMode", "Chế độ Auto", "Trạng thái", dash: true),
            Bit(RangeKind.ReadBit, 2, "WaitIn", "Chờ phôi", "Trạng thái"),
            Bit(RangeKind.ReadBit, 3, "WaitOut", "Chờ xả", "Trạng thái"),
            Bit(RangeKind.ReadBit, 4, "LaserOn", "Nguồn laser ON", "Laser", dash: true),
            Bit(RangeKind.ReadBit, 5, "ClampClosed", "Xylanh kẹp đóng", "Laser", dash: true),
            Bit(RangeKind.ReadBit, 6, "DoorClosed", "Cửa an toàn đóng", "Laser"),
            // Ghi Bit (PC → PLC)
            Bit(RangeKind.WriteBit, 0, "BtnStart", "START", "Điều khiển", dash: true),
            Bit(RangeKind.WriteBit, 1, "BtnStop", "STOP", "Điều khiển", dash: true),
            Bit(RangeKind.WriteBit, 2, "BtnReset", "Reset lỗi", "Điều khiển", dash: true),
            new() { Range = RangeKind.WriteBit, Offset = 3, Name = "AutoSelect", DataType = TagDataType.Bool, Description = "Chọn Auto", Group = "Điều khiển", ButtonMode = ButtonMode.Toggle, ShowOnDashboard = true },
            new() { Range = RangeKind.WriteBit, Offset = 4, Name = "BtnResetCount", DataType = TagDataType.Bool, Description = "Xóa bộ đếm", Group = "Điều khiển", ShowOnDashboard = true, WriteLevel = UserLevel.Engineer },
            // Đọc Word (PLC → PC)
            Word(0, "PlcHeartbeat", "Heartbeat PLC", "", "Hệ thống", TagDataType.Int16, dash: false),
            Word(2, "CountIn", "Số lượng vào", "pcs", "Sản lượng", TagDataType.Int32, log: true),
            Word(4, "CountOut", "Số lượng ra", "pcs", "Sản lượng", TagDataType.Int32, log: true),
            Word(6, "CycleTime", "Cycle time", "s", "Sản lượng", TagDataType.Int16, log: true, scale: 0.1),
            Word(7, "CycleTimeStd", "Cycle time chuẩn", "s", "Sản lượng", TagDataType.Int16, scale: 0.1),
            Word(8, "Availability", "Tỉ lệ vận hành", "%", "Sản lượng", TagDataType.Int16, log: true, scale: 0.1),
            new() { Range = RangeKind.ReadWord, Offset = 16, Name = "Model", DataType = TagDataType.String, Chars = 20, Description = "Model", Group = "Sản lượng" },
            Word(32, "PosX", "Tọa độ X", "mm", "Laser", TagDataType.Int32, dash: false, scale: 0.01),
            Word(34, "PosY", "Tọa độ Y", "mm", "Laser", TagDataType.Int32, dash: false, scale: 0.01),
            Word(36, "Frequency", "Tần số cắt", "kHz", "Laser", TagDataType.Int16),
            Word(37, "Power", "Công suất", "%", "Laser", TagDataType.Int16),
            Word(38, "CutCount", "Số lần cắt", "lần", "Laser", TagDataType.Int16),
            Word(39, "AirPressure", "Áp suất khí", "MPa", "Laser", TagDataType.Int16, scale: 0.01),
            // Ghi Word (PC → PLC), W100 = heartbeat PC
            new() { Range = RangeKind.WriteWord, Offset = 1, Name = "PowerSet", DataType = TagDataType.Int16, Description = "Công suất đặt", Unit = "%", Group = "Cài đặt", Min = 0, Max = 100, WriteLevel = UserLevel.Engineer },
            new() { Range = RangeKind.WriteWord, Offset = 2, Name = "FreqSet", DataType = TagDataType.Int16, Description = "Tần số đặt", Unit = "kHz", Group = "Cài đặt", Min = 1, Max = 100, WriteLevel = UserLevel.Engineer },
            new() { Range = RangeKind.WriteWord, Offset = 3, Name = "ProgramNo", DataType = TagDataType.Int16, Description = "Số chương trình cắt", Group = "Cài đặt", Min = 0, Max = 999, WriteLevel = UserLevel.Engineer },
        ],
        Alarms =
        [
            new() { Code = "ES-001", No = 0, Text = "Dừng khẩn cấp", Severity = AlarmSeverity.Error },
            new() { Code = "AIR-01", No = 1, Text = "Áp suất khí thấp", Severity = AlarmSeverity.Warning },
            new() { Code = "DR-01", No = 2, Text = "Cửa an toàn mở", Severity = AlarmSeverity.Error },
            new() { Code = "SV-01", No = 3, Text = "Lỗi servo", Severity = AlarmSeverity.Error },
            new() { Code = "MAT-01", No = 4, Text = "Sắp hết vật liệu", Severity = AlarmSeverity.Warning },
            new() { Code = "COM-01", No = 15, Text = "PLC không nhận được heartbeat từ SCADA", Severity = AlarmSeverity.Warning },
        ],
    };

    private static TagDefinition Bit(RangeKind range, int offset, string name, string desc, string group, bool dash = false, bool log = false) =>
        new() { Range = range, Offset = offset, Name = name, DataType = TagDataType.Bool, Description = desc, Group = group, ShowOnDashboard = dash, LogHistory = log };

    private static TagDefinition Word(int offset, string name, string desc, string unit, string group, TagDataType type,
        bool dash = true, bool log = false, double scale = 1) =>
        new() { Range = RangeKind.ReadWord, Offset = offset, Name = name, DataType = type, Description = desc, Unit = unit, Group = group, Scale = scale, ShowOnDashboard = dash, LogHistory = log };
}
