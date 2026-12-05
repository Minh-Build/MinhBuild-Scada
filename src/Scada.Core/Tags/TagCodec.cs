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

            default:
                throw new NotSupportedException(def.DataType.ToString());
        }
    }

    private static int ToInt32(short low, short high) => (ushort)low | (high << 16);

    private static short[] Split(int value) => [(short)(value & 0xFFFF), (short)(value >> 16)];
}
