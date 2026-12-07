using Scada.Core.Devices;
using Scada.Core.Tags;

namespace Scada.Tests;

internal static class TestHelpers
{
    public static async Task WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("Hết thời gian chờ");
            await Task.Delay(10);
        }
    }

    /// <summary>Cấu hình PLC nhỏ để test: dải nhanh 50 ms, không heartbeat.</summary>
    public static DeviceConfig SmallConfig() => new()
    {
        Id = "T1",
        Name = "Test",
        Type = DeviceConfig.TypeSimulator,
        HeartbeatOffset = -1,
        ReconnectDelayMs = 50,
        ReadBit = new DataRange { Start = "B0", Length = 32, IntervalMs = 50 },
        WriteBit = new DataRange { Start = "B100", Length = 32, IntervalMs = 50 },
        ReadWord = new DataRange { Start = "W0", Length = 64, IntervalMs = 50 },
        WriteWord = new DataRange { Start = "W100", Length = 32, IntervalMs = 50 },
        Alarm = new DataRange { Start = "W200", Length = 32, IntervalMs = 50 },
        Tags =
        [
            new() { Name = "Run", Range = RangeKind.ReadBit, Offset = 3, DataType = TagDataType.Bool },
            new() { Name = "Count", Range = RangeKind.ReadWord, Offset = 0, DataType = TagDataType.Int16 },
            new() { Name = "Temp", Range = RangeKind.ReadWord, Offset = 20, DataType = TagDataType.Float },
            new() { Name = "Start", Range = RangeKind.WriteBit, Offset = 0, DataType = TagDataType.Bool },
            new() { Name = "Speed", Range = RangeKind.WriteWord, Offset = 10, DataType = TagDataType.Int16, Min = 0, Max = 500 },
        ],
        Alarms =
        [
            new() { No = 0, Text = "Dừng khẩn" },
            new() { No = 17, Text = "Cửa mở", Severity = AlarmSeverity.Warning },
        ],
    };
}
