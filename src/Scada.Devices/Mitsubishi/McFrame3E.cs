using Scada.Core.Plc;

namespace Scada.Devices.Mitsubishi;

public sealed class McProtocolException(string message, int endCode = 0) : PlcResponseException(message, endCode)
{
    public int EndCode { get; } = endCode;
}

/// <summary>
/// Đóng gói / giải mã khung MC Protocol 3E dạng binary (SLMP) cho Mitsubishi Q / L / R / iQ-F.
/// Tách riêng khỏi phần TCP để kiểm thử được mà không cần PLC.
/// </summary>
public static class McFrame3E
{
    public const ushort CommandBatchRead = 0x0401;
    public const ushort CommandBatchWrite = 0x1401;
    /// <summary>Read Type Name: đọc tên loại CPU (ví dụ "R02CPU").</summary>
    public const ushort CommandReadTypeName = 0x0101;
    public const ushort SubWord = 0x0000;
    public const ushort SubBit = 0x0001;

    public const int MaxWordPoints = 960;
    public const int MaxBitPoints = 7168; // binary code (ASCII: 3584)

    /// <summary>Độ dài phần đầu phản hồi trước trường "data length".</summary>
    public const int ResponseHeaderLength = 9;

    public static byte DeviceCode(PlcDeviceType device) => device switch
    {
        PlcDeviceType.X => 0x9C,
        PlcDeviceType.Y => 0x9D,
        PlcDeviceType.M => 0x90,
        PlcDeviceType.L => 0x92,
        PlcDeviceType.F => 0x93,
        PlcDeviceType.B => 0xA0,
        PlcDeviceType.D => 0xA8,
        PlcDeviceType.W => 0xB4,
        PlcDeviceType.R => 0xAF,
        _ => throw new NotSupportedException($"Vùng nhớ {device} chưa hỗ trợ"),
    };

    public static byte[] BuildReadRequest(PlcAddress start, int count, bool bitUnit, ushort timer = 0x0010)
    {
        CheckCount(count, bitUnit);
        return Build(CommandBatchRead, bitUnit ? SubBit : SubWord, start, count, [], timer);
    }

    public static byte[] BuildWriteWordsRequest(PlcAddress start, IReadOnlyList<short> values, ushort timer = 0x0010)
    {
        CheckCount(values.Count, false);
        var data = new byte[values.Count * 2];
        for (int i = 0; i < values.Count; i++)
        {
            data[i * 2] = (byte)(values[i] & 0xFF);
            data[i * 2 + 1] = (byte)((values[i] >> 8) & 0xFF);
        }
        return Build(CommandBatchWrite, SubWord, start, values.Count, data, timer);
    }

    public static byte[] BuildWriteBitsRequest(PlcAddress start, IReadOnlyList<bool> values, ushort timer = 0x0010)
    {
        CheckCount(values.Count, true);
        return Build(CommandBatchWrite, SubBit, start, values.Count, PackBits(values), timer);
    }

    /// <summary>Lệnh 0101 Read Type Name (không có phần thiết bị).</summary>
    public static byte[] BuildReadTypeNameRequest(ushort timer = 0x0010)
    {
        const int requestLength = 6; // timer(2) + cmd(2) + sub(2)
        var frame = new byte[9 + requestLength];
        int i = 0;
        frame[i++] = 0x50; frame[i++] = 0x00;
        frame[i++] = 0x00;
        frame[i++] = 0xFF;
        frame[i++] = 0xFF; frame[i++] = 0x03;
        frame[i++] = 0x00;
        frame[i++] = requestLength; frame[i++] = 0x00;
        frame[i++] = (byte)timer; frame[i++] = (byte)(timer >> 8);
        frame[i++] = CommandReadTypeName & 0xFF; frame[i++] = CommandReadTypeName >> 8;
        frame[i++] = 0x00; frame[i] = 0x00;
        return frame;
    }

    /// <summary>Tên loại CPU: 16 byte ASCII đầu của dữ liệu trả về (bỏ khoảng trắng).</summary>
    public static string DecodeTypeName(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16) throw new McProtocolException("Thiếu dữ liệu tên CPU");
        return System.Text.Encoding.ASCII.GetString(data[..16]).Trim(' ', '\0');
    }

    /// <summary>Đọc độ dài phần thân từ 9 byte đầu của phản hồi.</summary>
    public static int GetBodyLength(ReadOnlySpan<byte> header)
    {
        if (header.Length < ResponseHeaderLength || header[0] != 0xD0 || header[1] != 0x00)
            throw new McProtocolException($"Phản hồi PLC sai định dạng (subheader {Hex(header[..Math.Min(2, header.Length)])})");
        return header[7] | (header[8] << 8);
    }

    /// <summary>Kiểm tra mã kết thúc, trả về phần dữ liệu.</summary>
    public static byte[] ParseResponseBody(ReadOnlySpan<byte> body)
    {
        if (body.Length < 2) throw new McProtocolException("Phản hồi PLC thiếu mã kết thúc");
        int endCode = body[0] | (body[1] << 8);
        if (endCode != 0)
            throw new McProtocolException($"PLC báo lỗi {endCode:X4}H: {DescribeEndCode(endCode)}", endCode);
        return body[2..].ToArray();
    }

    public static short[] DecodeWords(ReadOnlySpan<byte> data, int count)
    {
        if (data.Length < count * 2) throw new McProtocolException($"Thiếu dữ liệu: cần {count * 2} byte, nhận {data.Length}");
        var result = new short[count];
        for (int i = 0; i < count; i++)
            result[i] = (short)(data[i * 2] | (data[i * 2 + 1] << 8));
        return result;
    }

    /// <summary>Đơn vị bit: mỗi byte chứa 2 điểm, điểm đầu ở 4 bit cao.</summary>
    public static bool[] DecodeBits(ReadOnlySpan<byte> data, int count)
    {
        if (data.Length < (count + 1) / 2) throw new McProtocolException("Thiếu dữ liệu bit");
        var result = new bool[count];
        for (int i = 0; i < count; i++)
        {
            byte b = data[i / 2];
            result[i] = (i % 2 == 0 ? (b >> 4) & 0x1 : b & 0x1) == 1;
        }
        return result;
    }

    public static byte[] PackBits(IReadOnlyList<bool> values)
    {
        var data = new byte[(values.Count + 1) / 2];
        for (int i = 0; i < values.Count; i++)
        {
            if (!values[i]) continue;
            data[i / 2] |= (byte)(i % 2 == 0 ? 0x10 : 0x01);
        }
        return data;
    }

    private static byte[] Build(ushort command, ushort subCommand, PlcAddress start, int count, byte[] data, ushort timer)
    {
        if (start.Number > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(start), "Số thiết bị quá lớn");

        int requestLength = 12 + data.Length; // timer(2) + cmd(2) + sub(2) + dev(3) + code(1) + points(2) + data
        var frame = new byte[9 + requestLength];
        int i = 0;
        frame[i++] = 0x50; frame[i++] = 0x00;          // subheader
        frame[i++] = 0x00;                              // network No.
        frame[i++] = 0xFF;                              // PC No.
        frame[i++] = 0xFF; frame[i++] = 0x03;          // request destination module I/O No.
        frame[i++] = 0x00;                              // station No.
        frame[i++] = (byte)requestLength; frame[i++] = (byte)(requestLength >> 8);
        frame[i++] = (byte)timer; frame[i++] = (byte)(timer >> 8);
        frame[i++] = (byte)command; frame[i++] = (byte)(command >> 8);
        frame[i++] = (byte)subCommand; frame[i++] = (byte)(subCommand >> 8);
        frame[i++] = (byte)start.Number; frame[i++] = (byte)(start.Number >> 8); frame[i++] = (byte)(start.Number >> 16);
        frame[i++] = DeviceCode(start.Device);
        frame[i++] = (byte)count; frame[i++] = (byte)(count >> 8);
        data.CopyTo(frame, i);
        return frame;
    }

    /// <summary>Giải thích mã lỗi thường gặp (iQ-R Ethernet User's Manual, List of Error Codes).</summary>
    public static string DescribeEndCode(int endCode) => endCode switch
    {
        0x0055 => "PLC đang RUN và chưa cho phép ghi qua SLMP (GX Works3: Module Parameter → Own Node Settings → Enable/Disable Online Change = Enable All (SLMP))",
        0xC051 or 0xC052 or 0xC053 or 0xC054 => "số điểm đọc/ghi vượt giới hạn của CPU",
        0xC056 => "địa chỉ vượt giới hạn vùng nhớ của CPU (kiểm tra độ dài dải hoặc Device/Label Memory Area Setting)",
        0xC059 => "lệnh không được PLC hỗ trợ",
        0xC05A or 0xC05B => "không đọc/ghi được vùng nhớ này",
        0xC05C => "dữ liệu yêu cầu sai",
        0x4031 => "số thiết bị ngoài phạm vi của CPU",
        _ => "xem bảng mã lỗi trong manual",
    };

    private static void CheckCount(int count, bool bitUnit)
    {
        int max = bitUnit ? MaxBitPoints : MaxWordPoints;
        if (count < 1 || count > max)
            throw new ArgumentOutOfRangeException(nameof(count), $"Số điểm phải từ 1 đến {max}");
    }

    private static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes);
}
