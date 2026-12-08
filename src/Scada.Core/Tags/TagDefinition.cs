using System.Text.Json.Serialization;
using Scada.Core.Devices;
using Scada.Core.Security;

namespace Scada.Core.Tags;

public enum TagDataType
{
    Bool,   // 1 bit (chỉ trong dải Bit)
    Int16,  // 1 word
    Int32,  // 2 word, word thấp trước
    Float,  // 2 word, số thực 32-bit
    String, // chuỗi ASCII, 2 ký tự/word (byte thấp trước), số ký tự = Chars
}

public enum AlarmSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>Kiểu nút cho tag trong dải Ghi Bit.</summary>
public enum ButtonMode
{
    Pulse,   // Nhấn nhả: SCADA ghi 1, giữ 0,5 s rồi ghi 0 (PLC bắt sườn lên)
    Toggle,  // Bật/tắt: SCADA giữ trạng thái
}

/// <summary>Màu nút theo quy ước: Start xanh lá, Stop đỏ, Reset viền vàng, Normal xám. Auto = suy theo tên tag.</summary>
public enum ButtonRole
{
    Auto,
    Start,
    Stop,
    Reset,
    Normal,
}

/// <summary>
/// Định nghĩa một tag. Tag không có địa chỉ cố định: địa chỉ = địa chỉ đầu dải + Offset.
/// Đổi địa chỉ đầu dải thì mọi tag trong dải tự đổi theo.
/// </summary>
public sealed class TagDefinition
{
    public string Name { get; set; } = "";

    /// <summary>Dải chứa tag: ReadBit, WriteBit, ReadWord, WriteWord.</summary>
    public RangeKind Range { get; set; } = RangeKind.ReadWord;

    /// <summary>Vị trí trong dải: số bit (dải Bit) hoặc số word (dải Word), tính từ 0.</summary>
    public int Offset { get; set; }

    public TagDataType DataType { get; set; } = TagDataType.Int16;
    public string Description { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Group { get; set; } = "";

    /// <summary>Giá trị hiển thị = giá trị thô × Scale (ví dụ 0.01 cho 2 số lẻ).</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>Số chữ số lẻ khi hiển thị. -1 = tự động theo Scale/kiểu dữ liệu.</summary>
    public int Decimals { get; set; } = -1;

    public bool ShowOnDashboard { get; set; }
    public bool LogHistory { get; set; }

    /// <summary>Giới hạn khi ghi (dải Ghi Word). Null = không giới hạn.</summary>
    public double? Min { get; set; }
    public double? Max { get; set; }

    /// <summary>Cấp người dùng tối thiểu được ghi tag này.</summary>
    public UserLevel WriteLevel { get; set; } = UserLevel.Operator;

    /// <summary>Kiểu nút (chỉ dải Ghi Bit).</summary>
    public ButtonMode ButtonMode { get; set; } = ButtonMode.Pulse;

    /// <summary>Màu nút trên Chi tiết trạm. Auto: BtnStart → Start, BtnStop → Stop, BtnReset → Reset, còn lại Normal.</summary>
    public ButtonRole ButtonRole { get; set; } = ButtonRole.Auto;

    /// <summary>Số ký tự tối đa (chỉ kiểu String), ví dụ mã model 20 ký tự = 10 word.</summary>
    public int Chars { get; set; } = 16;

    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Description) ? Name : Description;
    [JsonIgnore] public bool IsWritable => Range is RangeKind.WriteBit or RangeKind.WriteWord;
    [JsonIgnore] public bool IsBitRange => Range is RangeKind.ReadBit or RangeKind.WriteBit;

    /// <summary>Số điểm chiếm trong dải: 1 bit, hoặc số word theo kiểu dữ liệu.</summary>
    [JsonIgnore] public int Length => IsBitRange ? 1
        : DataType == TagDataType.String ? (Math.Clamp(Chars, 1, 128) + 1) / 2
        : DataType.WordLength();

    public TagDefinition Clone() => (TagDefinition)MemberwiseClone();
}

public static class TagDataTypeExtensions
{
    /// <summary>Số word chiếm trong PLC.</summary>
    public static int WordLength(this TagDataType type) => type switch
    {
        TagDataType.Int32 or TagDataType.Float => 2,
        _ => 1,
    };
}
