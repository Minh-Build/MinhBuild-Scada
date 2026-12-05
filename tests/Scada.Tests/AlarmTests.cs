using Scada.Core.Alarms;
using Scada.Core.Config;
using Scada.Core.Tags;
using Scada.Devices.Simulation;

namespace Scada.Tests;

public class AlarmTests
{
    [Fact]
    public async Task Alarm_On_Off_Ack_Lifecycle()
    {
        var plc = new SimulatorPlc(enableDemo: false);
        var defs = new List<TagDefinition>
        {
            new() { Name = "Door", Address = "M502", DataType = TagDataType.Bool, Description = "Cửa mở", IsAlarm = true },
        };
        await using var tags = new TagService(plc, defs, new PlcOptions { HeartbeatAddress = "" }, 20);
        var alarms = new AlarmService(tags);
        tags.Start();
        await TagTests.WaitUntil(() => tags.Find("Door")!.IsGood);
        Assert.Empty(alarms.GetCurrent());

        // Bật lỗi
        plc.SetBit("M502", true);
        await TagTests.WaitUntil(() => alarms.ActiveCount == 1);
        var alarm = alarms.GetCurrent().Single();
        Assert.Equal("Cửa mở", alarm.Text);
        Assert.True(alarm.IsActive);

        // Hết lỗi nhưng chưa xác nhận → vẫn còn trong danh sách
        plc.SetBit("M502", false);
        await TagTests.WaitUntil(() => alarms.ActiveCount == 0);
        Assert.Single(alarms.GetCurrent());

        // Xác nhận → biến mất
        alarms.AcknowledgeAll();
        Assert.Empty(alarms.GetCurrent());
    }

    [Fact]
    public async Task Alarm_PlcConnectionLost()
    {
        var plc = new SimulatorPlc(enableDemo: false);
        // Cần ít nhất 1 tag để có truyền thông (và phát hiện mất kết nối)
        TagDefinition[] defs = [new() { Name = "Count", Address = "D0", DataType = TagDataType.Int16 }];
        await using var tags = new TagService(plc, defs, new PlcOptions { HeartbeatAddress = "", ReconnectDelayMs = 50 }, 20);
        var alarms = new AlarmService(tags);
        tags.Start();
        await TagTests.WaitUntil(() => tags.IsConnected);

        plc.SimulateFault = true;
        await TagTests.WaitUntil(() => alarms.ActiveCount == 1);
        Assert.Equal(AlarmService.PlcConnectionKey, alarms.GetCurrent().Single().TagName);

        plc.SimulateFault = false;
        await TagTests.WaitUntil(() => alarms.ActiveCount == 0);
    }
}
