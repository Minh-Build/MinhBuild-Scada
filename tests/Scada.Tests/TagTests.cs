using Scada.Core.Config;
using Scada.Core.Plc;
using Scada.Core.Tags;
using Scada.Devices.Simulation;

namespace Scada.Tests;

public class TagTests
{
    private static TagDefinition Def(string name, string address, TagDataType type, double scale = 1, bool writable = true) =>
        new() { Name = name, Address = address, DataType = type, Scale = scale, Writable = writable };

    [Theory]
    [InlineData(TagDataType.Int16, 1.0, -123.0)]
    [InlineData(TagDataType.Int16, 0.01, 2.55)]
    [InlineData(TagDataType.Int32, 1.0, 100000.0)]
    [InlineData(TagDataType.Int32, 1.0, -70000.0)]
    [InlineData(TagDataType.Float, 1.0, 45.5)]
    public void Codec_RoundTrip(TagDataType type, double scale, double value)
    {
        var def = Def("T", "D0", type, scale);
        var words = TagCodec.Encode(def, value);
        Assert.Equal(type.WordLength(), words.Length);
        Assert.Equal(value, TagCodec.Decode(def, words), 4);
    }

    [Theory]
    [InlineData(TagDataType.Int16, 1.0, -1, 42.0, "42")]
    [InlineData(TagDataType.Int16, 0.01, -1, 2.5, "2.50")]
    [InlineData(TagDataType.Int16, 0.1, -1, 12.3, "12.3")]
    [InlineData(TagDataType.Float, 1.0, -1, 49.819, "49.8")]
    [InlineData(TagDataType.Float, 1.0, 3, 49.8191, "49.819")]
    [InlineData(TagDataType.Int32, 1.0, 2, 5.0, "5.00")]
    public void DisplayValue_Decimals(TagDataType type, double scale, int decimals, double value, string expected)
    {
        var def = Def("T", "D0", type, scale);
        def.Decimals = decimals;
        var state = new TagState(def, PlcAddress.Parse("D0")) { Value = value, IsGood = true };
        Assert.Equal(expected, state.DisplayValue);
    }

    [Fact]
    public void Codec_Int16_Overflow_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TagCodec.Encode(Def("T", "D0", TagDataType.Int16), 40000));

    [Fact]
    public void Planner_MergesNearbyAddresses()
    {
        var tags = new[]
        {
            new TagState(Def("A", "D0", TagDataType.Int16), PlcAddress.Parse("D0")),
            new TagState(Def("B", "D10", TagDataType.Float), PlcAddress.Parse("D10")),
            new TagState(Def("C", "D500", TagDataType.Int16), PlcAddress.Parse("D500")),
            new TagState(Def("M", "M5", TagDataType.Bool), PlcAddress.Parse("M5")),
        };
        var blocks = TagReadPlanner.Plan(tags);

        Assert.Equal(3, blocks.Count);
        var first = blocks.Single(b => b.Start.Number == 0 && b.Start.Device == PlcDeviceType.D);
        Assert.Equal(12, first.Count); // D0..D11
        Assert.Equal(10, first.Items.Single(i => i.Tag.Definition.Name == "B").Offset);
        Assert.True(blocks.Single(b => b.Start.Device == PlcDeviceType.M).IsBit);
    }

    [Fact]
    public async Task TagService_ReadsAndWrites_WithSimulator()
    {
        var plc = new SimulatorPlc(enableDemo: false);
        var defs = new List<TagDefinition>
        {
            Def("Count", "D0", TagDataType.Int16),
            Def("Temp", "D20", TagDataType.Float),
            Def("Run", "M0", TagDataType.Bool),
            Def("Bad", "D1A", TagDataType.Int16),       // địa chỉ sai → bỏ qua
            Def("WrongType", "M1", TagDataType.Int16),  // vùng bit nhưng không phải Bool → bỏ qua
        };
        var options = new PlcOptions { UseSimulator = true, HeartbeatAddress = "D1000", HeartbeatIntervalMs = 0 };
        await using var service = new TagService(plc, defs, options, pollIntervalMs: 20);
        Assert.Equal(3, service.Tags.Count);
        Assert.Equal(2, service.ConfigErrors.Count);

        await plc.ConnectAsync(CancellationToken.None);
        plc.SetWord("D0", 42);
        plc.SetFloat("D20", 36.6f);
        plc.SetBit("M0", true);

        service.Start();
        await WaitUntil(() => service.Find("Count")!.IsGood);

        Assert.Equal(42, service.Find("Count")!.Value);
        Assert.Equal(36.6, service.Find("Temp")!.Value, 3);
        Assert.True(service.Find("Run")!.IsOn);
        Assert.NotEqual(0, plc.GetWord("D1000")); // heartbeat đã chạy

        await service.WriteAsync("Count", 7);
        Assert.Equal(7, plc.GetWord("D0"));
        await service.WriteAsync("Run", 0);
        Assert.False(plc.GetBit("M0"));
    }

    [Fact]
    public async Task TagService_MarksBad_WhenConnectionLost()
    {
        var plc = new SimulatorPlc(enableDemo: false);
        var options = new PlcOptions { HeartbeatAddress = "", ReconnectDelayMs = 50 };
        await using var service = new TagService(plc, [Def("Count", "D0", TagDataType.Int16)], options, pollIntervalMs: 20);
        service.Start();
        await WaitUntil(() => service.Find("Count")!.IsGood);

        plc.SimulateFault = true;
        await WaitUntil(() => !service.Find("Count")!.IsGood);
        Assert.False(service.IsConnected);
        Assert.NotNull(service.LastError);

        plc.SimulateFault = false;
        await WaitUntil(() => service.Find("Count")!.IsGood);
        Assert.True(service.IsConnected);
    }

    [Fact]
    public void FriendlyMessage_Vietnamese()
    {
        Assert.Equal("PLC đã đóng kết nối", TagService.FriendlyMessage(new EndOfStreamException()));
        Assert.Equal("Mất kết nối mạng với PLC", TagService.FriendlyMessage(new IOException("x")));
        Assert.Contains("từ chối", TagService.FriendlyMessage(
            new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused)));
    }

    internal static async Task WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("Hết thời gian chờ");
            await Task.Delay(10);
        }
    }
}
