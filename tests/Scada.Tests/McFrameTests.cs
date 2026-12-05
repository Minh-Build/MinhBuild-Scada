using Scada.Core.Plc;
using Scada.Devices.Mitsubishi;

namespace Scada.Tests;

public class McFrameTests
{
    [Fact]
    public void ReadRequest_D100_10Words()
    {
        var frame = McFrame3E.BuildReadRequest(PlcAddress.Parse("D100"), 10, bitUnit: false);
        byte[] expected =
        [
            0x50, 0x00, 0x00, 0xFF, 0xFF, 0x03, 0x00, // subheader, network, PC, I/O, station
            0x0C, 0x00,                               // độ dài = 12
            0x10, 0x00,                               // timer
            0x01, 0x04, 0x00, 0x00,                   // lệnh 0401, sub 0000
            0x64, 0x00, 0x00, 0xA8,                   // D100
            0x0A, 0x00,                               // 10 điểm
        ];
        Assert.Equal(expected, frame);
    }

    [Fact]
    public void ReadRequest_BitUnit_M0()
    {
        var frame = McFrame3E.BuildReadRequest(PlcAddress.Parse("M0"), 8, bitUnit: true);
        Assert.Equal(0x01, frame[13]); // sub-command 0001
        Assert.Equal(0x90, frame[18]); // mã M
    }

    [Fact]
    public void WriteWords_EncodesLittleEndian()
    {
        var frame = McFrame3E.BuildWriteWordsRequest(PlcAddress.Parse("D0"), [0x1234, -1]);
        Assert.Equal(9 + 12 + 4, frame.Length);
        Assert.Equal(16, frame[7]); // độ dài 12 + 4 byte dữ liệu
        Assert.Equal(new byte[] { 0x34, 0x12, 0xFF, 0xFF }, frame[21..]);
    }

    [Fact]
    public void Bits_PackAndDecode_RoundTrip()
    {
        bool[] values = [true, false, true, true, false];
        var packed = McFrame3E.PackBits(values);
        Assert.Equal(new byte[] { 0x10, 0x11, 0x00 }, packed);
        Assert.Equal(values, McFrame3E.DecodeBits(packed, values.Length));
    }

    [Fact]
    public void Response_OkAndError()
    {
        byte[] header = [0xD0, 0x00, 0x00, 0xFF, 0xFF, 0x03, 0x00, 0x06, 0x00];
        Assert.Equal(6, McFrame3E.GetBodyLength(header));

        var data = McFrame3E.ParseResponseBody([0x00, 0x00, 0x2A, 0x00, 0xFF, 0xFF]);
        Assert.Equal(new short[] { 42, -1 }, McFrame3E.DecodeWords(data, 2));

        var ex = Assert.Throws<McProtocolException>(() => McFrame3E.ParseResponseBody([0x51, 0xC0]));
        Assert.Equal(0xC051, ex.EndCode);
    }

    [Fact]
    public void Count_OutOfRange_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => McFrame3E.BuildReadRequest(PlcAddress.Parse("D0"), 961, false));
}
