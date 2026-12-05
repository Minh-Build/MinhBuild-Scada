namespace Scada.Core.Plc;

/// <summary>Loại vùng nhớ PLC (chuẩn Mitsubishi).</summary>
public enum PlcDeviceType
{
    X, // Input (bit, số hex)
    Y, // Output (bit, số hex)
    M, // Internal relay (bit)
    L, // Latch relay (bit)
    F, // Annunciator (bit)
    B, // Link relay (bit, số hex)
    D, // Data register (word)
    W, // Link register (word, số hex)
    R, // File register (word)
}

/// <summary>
/// Địa chỉ PLC, ví dụ "D100", "M10", "X1F".
/// X, Y, B, W dùng số hex (Q/R series). Với FX/iQ-F, X/Y dùng số bát phân (bật xyOctal).
/// </summary>
public readonly record struct PlcAddress(PlcDeviceType Device, int Number)
{
    public bool IsBitDevice => Device is PlcDeviceType.X or PlcDeviceType.Y or PlcDeviceType.M
        or PlcDeviceType.L or PlcDeviceType.F or PlcDeviceType.B;

    public static bool UsesHexNumber(PlcDeviceType device) =>
        device is PlcDeviceType.X or PlcDeviceType.Y or PlcDeviceType.B or PlcDeviceType.W;

    public PlcAddress Offset(int count) => new(Device, Number + count);

    public static PlcAddress Parse(string text, bool xyOctal = false)
    {
        if (TryParse(text, out var address, xyOctal)) return address;
        throw new FormatException($"Địa chỉ PLC không hợp lệ: '{text}'");
    }

    public static bool TryParse(string? text, out PlcAddress address, bool xyOctal = false)
    {
        address = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var s = text.Trim().ToUpperInvariant();
        if (s.Length < 2 || !char.IsLetter(s[0])) return false;
        if (!Enum.TryParse<PlcDeviceType>(s[..1], out var device)) return false;

        int numberBase = UsesHexNumber(device) ? 16 : 10;
        if (xyOctal && device is PlcDeviceType.X or PlcDeviceType.Y) numberBase = 8;

        try
        {
            int number = Convert.ToInt32(s[1..], numberBase);
            if (number < 0) return false;
            address = new PlcAddress(device, number);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
        {
            return false;
        }
    }

    public override string ToString() =>
        UsesHexNumber(Device) ? $"{Device}{Number:X}" : $"{Device}{Number}";
}
