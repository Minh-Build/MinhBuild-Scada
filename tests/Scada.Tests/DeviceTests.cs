using Scada.Core.Devices;
using Scada.Core.Plc;
using Scada.Core.Tags;
using Scada.Devices.Simulation;

namespace Scada.Tests;

public class DeviceTests
{
    [Fact]
    public void RangeMath_Addresses()
    {
        var b = PlcAddress.Parse("B100");
        var w = PlcAddress.Parse("W200");
        Assert.Equal("B10F", RangeMath.EndAddress(RangeKind.ReadBit, b, 16));
        Assert.Equal("W200.5", RangeMath.AlarmAddress(w, 5));
        Assert.Equal("W201.1", RangeMath.AlarmAddress(w, 17));
        Assert.Equal("B111", RangeMath.AlarmAddress(b, 17));
        Assert.Equal("W20F.F", RangeMath.EndAddress(RangeKind.Alarm, w, 256));
        var f = new TagDefinition { Range = RangeKind.ReadWord, Offset = 20, DataType = TagDataType.Float };
        Assert.Equal("W14–W15", RangeMath.TagAddress(PlcAddress.Parse("W0"), f));
        Assert.Equal(16, RangeMath.WordCount(RangeKind.Alarm, 256));
        Assert.Equal(2, RangeMath.WordCount(RangeKind.ReadBit, 17));
    }

    [Fact]
    public void Validator_DemoDevice_IsValid() => Assert.Empty(DeviceValidator.Validate(DemoDevice.Create()));

    [Fact]
    public void Validator_DetectsErrors()
    {
        var d = TestHelpers.SmallConfig();
        d.WriteWord.Start = "W10";                                   // chồng lên Đọc Word (W0–W3F)
        d.ReadBit.Start = "D0";                                      // sai vùng
        d.Tags.Add(new() { Name = "Out", Range = RangeKind.ReadWord, Offset = 63, DataType = TagDataType.Float }); // vượt dải
        d.Tags.Add(new() { Name = "Count", Range = RangeKind.ReadWord, Offset = 5 }); // trùng tên
        d.Alarms.Add(new() { No = 3, Text = "  " });                 // trống
        d.Alarms.Add(new() { No = 0, Text = "Trùng" });              // trùng số
        d.Alarms.Add(new() { No = 40, Text = "Ngoài dải" });         // ngoài dải
        var errors = DeviceValidator.Validate(d);
        Assert.Contains(errors, e => e.Contains("chồng"));
        Assert.Contains(errors, e => e.Contains("chỉ dùng vùng B"));
        Assert.Contains(errors, e => e.Contains("'Out'") && e.Contains("ngoài dải"));
        Assert.Contains(errors, e => e.Contains("trùng tên"));
        Assert.Contains(errors, e => e.Contains("số 3 chưa có nội dung"));
        Assert.Contains(errors, e => e.Contains("số 0 bị trùng"));
        Assert.Contains(errors, e => e.Contains("số 40") && e.Contains("ngoài dải"));
    }

    [Fact]
    public void Validator_DuplicateIds()
    {
        var a = TestHelpers.SmallConfig();
        var b = TestHelpers.SmallConfig();
        Assert.Contains(DeviceValidator.ValidateAll([a, b]), e => e.Contains("trùng"));
    }

    [Fact]
    public async Task Device_ReadsRanges_WritesTags_AndFollowsAddressChange()
    {
        var cfg = TestHelpers.SmallConfig();
        var plc = new SimulatorPlc();
        await using var device = new DeviceService(cfg, plc);
        Assert.Equal("B3", device.Find("Run")!.Address);
        Assert.Equal("W14–W15", device.Find("Temp")!.Address);

        await plc.ConnectAsync(CancellationToken.None);
        plc.SetBit("B3", true);
        plc.SetWord("W0", 42);
        plc.SetFloat("W14", 36.6f);
        plc.SetWordBit("W201", 1, true); // alarm 17

        device.Start();
        await TestHelpers.WaitUntil(() => device.Find("Count")!.IsGood && device.GetAlarmBit(17) == true);
        Assert.True(device.Find("Run")!.IsOn);
        Assert.Equal(42, device.Find("Count")!.Value);
        Assert.Equal(36.6, device.Find("Temp")!.Value, 3);
        Assert.False(device.GetAlarmBit(0));

        await device.WriteAsync("Speed", 120);
        Assert.Equal(120, plc.GetWord("W10A"));
        await device.WriteAsync("Start", 1);
        Assert.True(plc.GetBit("B100"));
        await TestHelpers.WaitUntil(() => device.Find("Speed")!.Value == 120);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => device.WriteAsync("Speed", 999));
        await Assert.ThrowsAsync<InvalidOperationException>(() => device.WriteAsync("Count", 1));

        // Đổi địa chỉ đầu dải → tag tự đổi địa chỉ
        var moved = cfg.Clone();
        moved.ReadWord.Start = "W1000";
        await using var device2 = new DeviceService(moved, new SimulatorPlc());
        Assert.Equal("W1000", device2.Find("Count")!.Address);
        Assert.Equal("W1014–W1015", device2.Find("Temp")!.Address);
    }

    [Fact]
    public async Task Device_Heartbeat_WritesWriteWordOffset()
    {
        var cfg = TestHelpers.SmallConfig();
        cfg.HeartbeatOffset = 0;
        cfg.HeartbeatIntervalMs = 0;
        var plc = new SimulatorPlc();
        await using var device = new DeviceService(cfg, plc);
        device.Start();
        // Heartbeat PC chỉ đảo 0 ↔ 1, không tăng dần
        await TestHelpers.WaitUntil(() => plc.IsConnected && plc.GetWord("W100") == 1);
        await TestHelpers.WaitUntil(() => plc.GetWord("W100") == 0);
        await TestHelpers.WaitUntil(() => plc.GetWord("W100") == 1);
        for (int i = 0; i < 20; i++)
        {
            Assert.InRange(plc.GetWord("W100"), 0, 1);
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Device_MarksBad_WhenConnectionLost_ThenReconnects()
    {
        var plc = new SimulatorPlc();
        await using var device = new DeviceService(TestHelpers.SmallConfig(), plc);
        device.Start();
        await TestHelpers.WaitUntil(() => device.Find("Count")!.IsGood);

        plc.SimulateFault = true;
        await TestHelpers.WaitUntil(() => !device.Find("Count")!.IsGood);
        Assert.False(device.IsConnected);
        Assert.NotNull(device.LastError);

        plc.SimulateFault = false;
        await TestHelpers.WaitUntil(() => device.Find("Count")!.IsGood);
    }

    [Fact]
    public async Task Device_LargeRange_SplitsRequests()
    {
        var cfg = TestHelpers.SmallConfig();
        cfg.ReadWord.Length = 2000; // > 960 word → 3 lần đọc
        cfg.WriteWord.Start = "W1000";
        cfg.Alarm.Start = "W1100";
        cfg.Tags.Add(new() { Name = "Far", Range = RangeKind.ReadWord, Offset = 1999 });
        var plc = new SimulatorPlc();
        await plc.ConnectAsync(CancellationToken.None);
        plc.SetWord("W7CF", 7); // 0x7CF = 1999
        await using var device = new DeviceService(cfg, plc);
        device.Start();
        await TestHelpers.WaitUntil(() => device.Find("Far")!.IsGood);
        Assert.Equal(7, device.Find("Far")!.Value);
    }

    /// <summary>PLC giả: đọc bình thường, nhưng từ chối mọi lệnh ghi (như GX Works3 để "Disable All (SLMP)").</summary>
    private sealed class RejectWritesPlc(SimulatorPlc inner) : IPlc
    {
        public string Name => "Từ chối ghi";
        public bool IsConnected => inner.IsConnected;
        public Task ConnectAsync(CancellationToken ct) => inner.ConnectAsync(ct);
        public Task DisconnectAsync() => inner.DisconnectAsync();
        public Task<short[]> ReadWordsAsync(PlcAddress s, int c, CancellationToken ct) => inner.ReadWordsAsync(s, c, ct);
        public Task<bool[]> ReadBitsAsync(PlcAddress s, int c, CancellationToken ct) => inner.ReadBitsAsync(s, c, ct);
        public Task WriteWordsAsync(PlcAddress s, IReadOnlyList<short> v, CancellationToken ct) =>
            throw new Scada.Devices.Mitsubishi.McProtocolException("PLC báo lỗi 0055H", 0x55);
        public Task WriteBitsAsync(PlcAddress s, IReadOnlyList<bool> v, CancellationToken ct) =>
            throw new Scada.Devices.Mitsubishi.McProtocolException("PLC báo lỗi 0055H", 0x55);
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    [Fact]
    public async Task Device_PlcRejectsWrites_StaysConnected_WithWarning()
    {
        var cfg = TestHelpers.SmallConfig();
        cfg.HeartbeatOffset = 0;
        cfg.HeartbeatIntervalMs = 0;
        var sim = new SimulatorPlc();
        await sim.ConnectAsync(CancellationToken.None);
        sim.SetWord("W0", 5);
        await using var devices = new DeviceManager([cfg], _ => new RejectWritesPlc(sim));
        var alarms = new Scada.Core.Alarms.AlarmService(devices);
        devices.Start();
        var device = devices.Devices[0];

        await TestHelpers.WaitUntil(() => device.Find("Count")!.IsGood && device.Warning is not null);
        Assert.True(device.IsConnected);                       // vẫn kết nối
        Assert.Equal(5, device.Find("Count")!.Value);          // vẫn đọc được
        Assert.Contains("Heartbeat", device.Warning);
        await TestHelpers.WaitUntil(() => alarms.GetCurrent().Any(a => a.TagName == "T1/COMWARN"));
        Assert.DoesNotContain(alarms.GetCurrent(), a => a.TagName == "T1/CONN");
        await Assert.ThrowsAsync<Scada.Devices.Mitsubishi.McProtocolException>(() => device.WriteAsync("Speed", 1));
    }

    [Fact]
    public void EndCode_Described() =>
        Assert.Contains("Enable All (SLMP)", Scada.Devices.Mitsubishi.McFrame3E.DescribeEndCode(0x55));

    [Fact]
    public void FriendlyMessage_Vietnamese()
    {
        Assert.Equal("PLC đã đóng kết nối", DeviceService.FriendlyMessage(new EndOfStreamException()));
        Assert.Equal("Mất kết nối mạng với PLC", DeviceService.FriendlyMessage(new IOException("x")));
        Assert.Contains("từ chối", DeviceService.FriendlyMessage(
            new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused)));
    }

    [Fact]
    public async Task DemoMachine_FollowsChangedAddresses()
    {
        var cfg = DemoDevice.Create();
        cfg.ReadWord.Start = "W500";
        cfg.WriteWord.Start = "W600";
        cfg.Alarm.Start = "B400";
        Assert.Empty(DeviceValidator.Validate(cfg));
        var plc = new SimulatorPlc(cfg);
        await using var device = new DeviceService(cfg, plc);
        device.Start();
        await TestHelpers.WaitUntil(() => device.Find("Model") is { IsGood: true, Text: "14-ABCDEFGHIKMNOP" });
        Assert.Equal("W510–W519", device.Find("Model")!.Address);
    }

    [Fact]
    public void String_EncodeDecode_LikeMitsubishiMov()
    {
        var words = TagCodec.EncodeString("14-ABC", 4);
        Assert.Equal((short)0x3431, words[0]); // '1' byte thấp, '4' byte cao
        Assert.Equal("14-ABC", TagCodec.DecodeString(words));
        Assert.Equal("AB", TagCodec.DecodeString([0x4241, 0, 0x4443]));
        Assert.Equal(10, new TagDefinition { Range = RangeKind.ReadWord, DataType = TagDataType.String, Chars = 20 }.Length);
    }

    [Fact]
    public void StationTemplate_IsValid() =>
        Assert.Empty(DeviceValidator.Validate(StationTemplate.Create("S1", "Trạm 01", "Cắt Laser")));

    [Fact]
    public async Task PlcHeartbeat_Stopped_MeansNotAlive_EvenIfConnected()
    {
        var cfg = TestHelpers.SmallConfig();
        cfg.PlcHeartbeatOffset = 30;
        cfg.PlcHeartbeatTimeoutMs = 400;
        var plc = new SimulatorPlc();
        await using var device = new DeviceService(cfg, plc);
        device.Start();
        await TestHelpers.WaitUntil(() => device.IsConnected);

        // PLC "STOP": word heartbeat không đổi → mất kết nối dù mạng vẫn thông
        await TestHelpers.WaitUntil(() => !device.IsAlive);
        Assert.True(device.IsConnected);
        Assert.Contains("heartbeat", device.LostReason!);

        // PLC chạy lại: heartbeat tăng → sống lại
        using var cts = new CancellationTokenSource();
        var beat = Task.Run(async () =>
        {
            short v = 0;
            while (!cts.IsCancellationRequested) { plc.SetWord("W1E", ++v); await Task.Delay(100); }
        });
        await TestHelpers.WaitUntil(() => device.IsAlive && device.BeatCount >= 2);
        await cts.CancelAsync();
        await beat;
    }

    [Fact]
    public async Task WriteRaw_OnlyWriteRanges_AndReadBack()
    {
        var cfg = TestHelpers.SmallConfig();
        var plc = new SimulatorPlc();
        await using var device = new DeviceService(cfg, plc);
        device.Start();
        await TestHelpers.WaitUntil(() => device.IsConnected);

        await device.WriteRawAsync(RangeKind.WriteWord, 5, 0xABCD);   // W105, giá trị > 32767 vẫn ghi được (16 bit)
        await device.WriteRawAsync(RangeKind.WriteBit, 7, 1);         // B107
        Assert.Equal(unchecked((short)0xABCD), plc.GetWord("W105"));
        Assert.True(plc.GetBit("B107"));
        await TestHelpers.WaitUntil(() => device.Ranges[RangeKind.WriteWord].GetWord(5) == unchecked((short)0xABCD));

        await Assert.ThrowsAsync<InvalidOperationException>(() => device.WriteRawAsync(RangeKind.ReadWord, 0, 1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => device.WriteRawAsync(RangeKind.WriteWord, 99, 1));
    }
}
