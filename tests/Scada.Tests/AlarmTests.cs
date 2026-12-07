using Scada.Core.Alarms;
using Scada.Core.Devices;
using Scada.Devices.Simulation;

namespace Scada.Tests;

public class AlarmTests
{
    [Fact]
    public async Task Alarm_On_Off_Ack_Lifecycle()
    {
        var plc = new SimulatorPlc();
        await using var devices = new DeviceManager([TestHelpers.SmallConfig()], _ => plc);
        var alarms = new AlarmService(devices);
        devices.Start();
        var device = devices.Devices[0];
        await TestHelpers.WaitUntil(() => device.GetAlarmBit(17) is not null);
        Assert.Empty(alarms.GetCurrent());

        plc.SetWordBit("W201", 1, true); // alarm 17 (W200 + 17/16 = W201, bit 1)
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 1);
        var alarm = alarms.GetCurrent().Single();
        Assert.Equal("Cửa mở", alarm.Text);
        Assert.Equal("Test", alarm.Source);

        plc.SetWordBit("W201", 1, false);
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 0);
        Assert.Single(alarms.GetCurrent()); // hết lỗi nhưng chưa xác nhận

        alarms.AcknowledgeAll("tester");
        Assert.Empty(alarms.GetCurrent());
    }

    [Fact]
    public async Task Alarm_PlcConnectionLost()
    {
        var plc = new SimulatorPlc();
        await using var devices = new DeviceManager([TestHelpers.SmallConfig()], _ => plc);
        var alarms = new AlarmService(devices) { ConnectionClearDelay = TimeSpan.Zero };
        devices.Start();
        await TestHelpers.WaitUntil(() => devices.Devices[0].IsConnected);

        plc.SimulateFault = true;
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 1);
        Assert.Equal("T1/CONN", alarms.GetCurrent().Single().TagName);

        plc.SimulateFault = false;
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 0);
    }

    [Fact]
    public async Task Alarm_TwoPlcs_Independent_AndAttachKeepsAlarms()
    {
        var plc1 = new SimulatorPlc();
        var plc2 = new SimulatorPlc();
        var c1 = TestHelpers.SmallConfig();
        var c2 = TestHelpers.SmallConfig();
        c2.Id = "T2";
        c2.Name = "Test 2";
        var map = new Dictionary<string, SimulatorPlc> { ["T1"] = plc1, ["T2"] = plc2 };
        var devices = new DeviceManager([c1, c2], c => map[c.Id]);
        var alarms = new AlarmService(devices);
        devices.Start();
        await TestHelpers.WaitUntil(() => devices.Devices.All(d => d.GetAlarmBit(0) is not null));

        plc2.SetWordBit("W200", 0, true);
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 1);
        Assert.Equal("Test 2", alarms.GetCurrent().Single().Source);

        // Đổi cấu hình (bỏ T1): alarm của T2 vẫn còn
        await devices.StopAsync();
        var plc2b = new SimulatorPlc();
        await plc2b.ConnectAsync(CancellationToken.None);
        plc2b.SetWordBit("W200", 0, true);
        await using var fresh = new DeviceManager([c2], _ => plc2b);
        alarms.Attach(fresh);
        fresh.Start();
        await Task.Delay(200);
        Assert.Equal(1, alarms.ActiveCount);
        await devices.DisposeAsync();
    }

    [Fact]
    public async Task Alarm_ConnectionLost_ClearsOnlyAfterDelay()
    {
        var plc = new SimulatorPlc();
        await using var devices = new DeviceManager([TestHelpers.SmallConfig()], _ => plc);
        var alarms = new AlarmService(devices) { ConnectionClearDelay = TimeSpan.FromMilliseconds(600) };
        devices.Start();
        await TestHelpers.WaitUntil(() => devices.Devices[0].IsConnected);

        plc.SimulateFault = true;
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 1);
        plc.SimulateFault = false;
        await TestHelpers.WaitUntil(() => devices.Devices[0].IsAlive);
        await Task.Delay(250);
        Assert.Equal(1, alarms.ActiveCount); // vừa kết nối lại: alarm vẫn giữ
        await TestHelpers.WaitUntil(() => alarms.ActiveCount == 0);
    }
}
