namespace Scada.Core.Tags;

/// <summary>Chuyển đổi giữa word PLC và giá trị tag.</summary>
public static class TagCodec
{
    public static double Decode(TagDefinition def, ReadOnlySpan<short> words) => def.DataType switch
    {
        TagDataType.Bool => words[0] != 0 ? 1 : 0,
        TagDataType.Int16 => words[0] * def.Scale,
        TagDataType.Int32 => ToInt32(words[0], words[1]) * def.Scale,
        TagDataType.Float => BitConverter.Int32BitsToSingle(ToInt32(words[0], words[1])) * def.Scale,
        TagDataType.String => 0,
        _ => throw new NotSupportedException(def.DataType.ToString()),
    };

    public static short[] Encode(TagDefinition def, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Giá trị không hợp lệ");

        double scale = def.Scale == 0 ? 1.0 : def.Scale;
        double raw = value / scale;

        switch (def.DataType)
        {
            case TagDataType.Bool:
                return [(short)(value != 0 ? 1 : 0)];

            case TagDataType.Int16:
                raw = Math.Round(raw);
                if (raw < short.MinValue || raw > short.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(value), $"Giá trị vượt giới hạn Int16 ({short.MinValue * scale} .. {short.MaxValue * scale})");
                return [(short)raw];

            case TagDataType.Int32:
                raw = Math.Round(raw);
                if (raw < int.MinValue || raw > int.MaxValue)
                    throw new ArgumentOutOfRangeException(nameof(value), "Giá trị vượt giới hạn Int32");
                return Split((int)raw);

            case TagDataType.Float:
                return Split(BitConverter.SingleToInt32Bits((float)raw));

            case TagDataType.String:
                throw new NotSupportedException("Chưa hỗ trợ ghi tag kiểu chuỗi");

            default:
                throw new NotSupportedException(def.DataType.ToString());
        }
    }

    /// <summary>Đọc chuỗi ASCII từ word PLC (byte thấp = ký tự đầu, dừng ở ký tự 0), như lệnh $MOV.</summary>
    public static string DecodeString(ReadOnlySpan<short> words)
    {
        var chars = new char[words.Length * 2];
        int n = 0;
        foreach (var w in words)
        {
            int lo = w & 0xFF, hi = (w >> 8) & 0xFF;
            if (lo == 0) break;
            chars[n++] = lo is >= 32 and < 127 ? (char)lo : '?';
            if (hi == 0) break;
            chars[n++] = hi is >= 32 and < 127 ? (char)hi : '?';
        }
        return new string(chars, 0, n).Trim();
    }

    /// <summary>Ghi chuỗi ASCII thành word PLC (dùng cho mô phỏng và test).</summary>
    public static short[] EncodeString(string text, int words)
    {
        var packed = new int[words];
        for (int i = 0; i < text.Length && i < words * 2; i++)
        {
            int b = text[i] < 128 ? text[i] : '?';
            packed[i / 2] |= i % 2 == 0 ? b : b << 8;
        }
        return packed.Select(w => unchecked((short)w)).ToArray();
    }

    private static int ToInt32(short low, short high) => (ushort)low | (high << 16);

    private static short[] Split(int value) => [(short)(value & 0xFFFF), (short)(value >> 16)];
}
