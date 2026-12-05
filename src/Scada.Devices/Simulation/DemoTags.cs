using Scada.Core.Tags;

namespace Scada.Devices.Simulation;

/// <summary>Danh sách tag mẫu, khớp với máy mô phỏng. Dùng khi chưa có config/tags.json.</summary>
public static class DemoTags
{
    public static List<TagDefinition> Create() =>
    [
        new() { Name = "Running", Address = "M0", DataType = TagDataType.Bool, Description = "Máy đang chạy", Group = "Trạng thái", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "AutoMode", Address = "M1", DataType = TagDataType.Bool, Description = "Chế độ Auto", Group = "Trạng thái", ShowOnDashboard = true },
        new() { Name = "CountTotal", Address = "D0", DataType = TagDataType.Int16, Description = "Tổng sản phẩm", Unit = "pcs", Group = "Sản lượng", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "CountOK", Address = "D1", DataType = TagDataType.Int16, Description = "Sản phẩm OK", Unit = "pcs", Group = "Sản lượng", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "CountNG", Address = "D2", DataType = TagDataType.Int16, Description = "Sản phẩm NG", Unit = "pcs", Group = "Sản lượng", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "CycleTime", Address = "D10", DataType = TagDataType.Int16, Scale = 0.01, Description = "Cycle time", Unit = "s", Group = "Sản lượng", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "Temperature", Address = "D20", DataType = TagDataType.Float, Description = "Nhiệt độ", Unit = "°C", Group = "Thông số", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "Pressure", Address = "D30", DataType = TagDataType.Int16, Scale = 0.01, Description = "Áp suất khí", Unit = "MPa", Group = "Thông số", ShowOnDashboard = true, LogHistory = true },
        new() { Name = "SpeedSet", Address = "D100", DataType = TagDataType.Int16, Description = "Tốc độ đặt", Unit = "mm/s", Group = "Cài đặt", Writable = true },
        new() { Name = "BtnStart", Address = "M100", DataType = TagDataType.Bool, Description = "START", Group = "Điều khiển", Writable = true, ShowOnDashboard = true },
        new() { Name = "BtnStop", Address = "M101", DataType = TagDataType.Bool, Description = "STOP", Group = "Điều khiển", Writable = true, ShowOnDashboard = true },
        new() { Name = "BtnResetCount", Address = "M102", DataType = TagDataType.Bool, Description = "Xóa bộ đếm", Group = "Điều khiển", Writable = true, ShowOnDashboard = true },
        new() { Name = "AlmEmergency", Address = "M500", DataType = TagDataType.Bool, Description = "Dừng khẩn cấp", Group = "Alarm", IsAlarm = true, AlarmSeverity = AlarmSeverity.Error, Writable = true },
        new() { Name = "AlmLowPressure", Address = "M501", DataType = TagDataType.Bool, Description = "Áp suất khí thấp", Group = "Alarm", IsAlarm = true, AlarmSeverity = AlarmSeverity.Warning },
        new() { Name = "AlmDoorOpen", Address = "M502", DataType = TagDataType.Bool, Description = "Cửa an toàn mở", Group = "Alarm", IsAlarm = true, AlarmSeverity = AlarmSeverity.Error, Writable = true },
        new() { Name = "AlmServoX", Address = "M503", DataType = TagDataType.Bool, Description = "Lỗi servo trục X", Group = "Alarm", IsAlarm = true, AlarmSeverity = AlarmSeverity.Error },
    ];
}
