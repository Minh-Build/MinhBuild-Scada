using Scada.Core.Plc;

namespace Scada.Tests;

public class PlcAddressTests
{
    [Theory]
    [InlineData("D100", PlcDeviceType.D, 100)]
    [InlineData("m10", PlcDeviceType.M, 10)]
    [InlineData(" X1F ", PlcDeviceType.X, 0x1F)]
    [InlineData("YA0", PlcDeviceType.Y, 0xA0)]
    [InlineData("W10", PlcDeviceType.W, 0x10)]
    [InlineData("R32767", PlcDeviceType.R, 32767)]
    public void Parse_Valid(string text, PlcDeviceType device, int number)
    {
        var a = PlcAddress.Parse(text);
        Assert.Equal(device, a.Device);
        Assert.Equal(number, a.Number);
    }

    [Fact]
    public void Parse_Octal_ForFx()
    {
        Assert.Equal(15, PlcAddress.Parse("X17", xyOctal: true).Number);
        Assert.Equal(17, PlcAddress.Parse("M17", xyOctal: true).Number); // M luôn thập phân
    }

    [Theory]
    [InlineData("")]
    [InlineData("D")]
    [InlineData("Q100")]
    [InlineData("1D00")]
    [InlineData("D1A")]
    [InlineData("X18G")]
    public void Parse_Invalid(string text) => Assert.False(PlcAddress.TryParse(text, out _));

    [Fact]
    public void BitDevice_Detection()
    {
        Assert.True(PlcAddress.Parse("M0").IsBitDevice);
        Assert.True(PlcAddress.Parse("X0").IsBitDevice);
        Assert.False(PlcAddress.Parse("D0").IsBitDevice);
    }

    [Fact]
    public void ToString_UsesHexForX() => Assert.Equal("X1F", PlcAddress.Parse("X1F").ToString());
}
