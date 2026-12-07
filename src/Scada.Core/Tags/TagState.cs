using System.Globalization;

namespace Scada.Core.Tags;

/// <summary>Giá trị hiện tại của một tag, được DeviceService cập nhật liên tục.</summary>
public sealed class TagState
{
    public TagState(TagDefinition definition, string address)
    {
        Definition = definition;
        Address = address;
    }

    public TagDefinition Definition { get; }

    /// <summary>Địa chỉ PLC thực tế (đã tính từ dải), ví dụ "W10" hoặc "W20–W21".</summary>
    public string Address { get; }

    /// <summary>Giá trị đã nhân Scale. Bool: 1 = ON, 0 = OFF.</summary>
    public double Value { get; internal set; }

    /// <summary>False khi chưa đọc được hoặc mất kết nối.</summary>
    public bool IsGood { get; internal set; }

    public DateTime Timestamp { get; internal set; }

    /// <summary>Giá trị chuỗi (chỉ kiểu String).</summary>
    public string Text { get; internal set; } = "";

    public bool IsOn => IsGood && Value != 0;

    public string DisplayValue
    {
        get
        {
            if (!IsGood) return "---";
            if (Definition.DataType == TagDataType.Bool) return Value != 0 ? "ON" : "OFF";
            if (Definition.DataType == TagDataType.String) return Text;
            return Value.ToString("F" + DisplayDecimals, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Số lẻ hiển thị: theo Decimals nếu khai báo, nếu không thì suy ra từ Scale (0.01 → 2).</summary>
    public int DisplayDecimals
    {
        get
        {
            if (Definition.Decimals >= 0) return Math.Min(Definition.Decimals, 6);
            int fromScale = Definition.Scale is > 0 and < 1
                ? Math.Clamp((int)Math.Ceiling(-Math.Log10(Definition.Scale) - 1e-9), 0, 6)
                : 0;
            return Definition.DataType == TagDataType.Float ? Math.Max(1, fromScale) : fromScale;
        }
    }
}
