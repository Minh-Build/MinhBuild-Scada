using Scada.Core.Devices;
using Scada.Devices.Mitsubishi;
using Xunit;

namespace Scada.Tests;

public class ConnectionTests
{
    [Theory]
    [InlineData("192.168.3.11", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData(" 10.0.0.5 ", true)]
    [InlineData("127.1", false)]
    [InlineData("192.168.3", false)]
    [InlineData("192.168.03.1", false)]
    [InlineData("192.168.3.256", false)]
    [InlineData("192.168.3.1.5", false)]
    [InlineData("::1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("abc", false)]
    [InlineData("", false)]
    public void IPv4_StrictFormat(string ip, bool ok) => Assert.Equal(ok, DeviceValidator.IsValidIPv4(ip));

    [Fact]
    public void ShortIp_IsRejected()
    {
        var d = StationTemplate.Create("S1", "Trạm 01", "Cắt Laser", ip: "127.1");
        Assert.Contains(DeviceValidator.Validate(d), e => e.Contains("IP"));
    }

    [Fact]
    public void DuplicateEndpoint_OnlyForEnabled()
    {
        var a = StationTemplate.Create("S1", "Trạm 01", "Cắt Laser", ip: "192.168.3.11");
        var b = StationTemplate.Create("S2", "Trạm 02", "Hàn", ip: "192.168.3.11");
        Assert.Contains(DeviceValidator.ValidateAll([a, b]), e => e.Contains("trùng với Trạm 01"));

        b.Enabled = false;
        Assert.DoesNotContain(DeviceValidator.ValidateAll([a, b]), e => e.Contains("trùng với"));

        b.Enabled = true;
        b.Port = 5001;   // cùng IP khác port: hợp lệ (PLC mở nhiều port)
        Assert.DoesNotContain(DeviceValidator.ValidateAll([a, b]), e => e.Contains("trùng với"));
    }

    [Fact]
    public void ReadTypeName_Frame()
    {
        var f = McFrame3E.BuildReadTypeNameRequest();
        Assert.Equal(new byte[] { 0x50, 0x00, 0x00, 0xFF, 0xFF, 0x03, 0x00, 0x06, 0x00, 0x10, 0x00, 0x01, 0x01, 0x00, 0x00 }, f);
        var data = new byte[18];
        System.Text.Encoding.ASCII.GetBytes("R02CPU          ").CopyTo(data, 0);
        data[16] = 0x48; data[17] = 0x36;
        Assert.Equal("R02CPU", McFrame3E.DecodeTypeName(data));
    }
}
