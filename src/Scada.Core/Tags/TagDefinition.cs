namespace Scada.Core.Tags;

public enum TagDataType
{
    Bool,   // 1 bit (hoặc 1 word khác 0)
    Int16,  // 1 word
    Int32,  // 2 word, word thấp trước
    Float,  // 2 word, số thực 32-bit
}

public enum AlarmSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>Định nghĩa một tag (được khai báo trong config/tags.json hoặc nhập từ Excel).</summary>
public sealed class TagDefinition
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public TagDataType DataType { get; set; } = TagDataType.Int16;
    public string Description { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Group { get; set; } = "";

    /// <summary>Giá trị hiển thị = giá trị thô × Scale (ví dụ 0.01 cho 2 số lẻ).</summary>
    public double Scale { get; set; } = 1.0;

    /// <summary>Số chữ số lẻ khi hiển thị. -1 = tự động theo Scale/kiểu dữ liệu.</summary>
    public int Decimals { get; set; } = -1;

    public bool Writable { get; set; }
    public bool ShowOnDashboard { get; set; }
    public bool LogHistory { get; set; }

    /// <summary>Tag là alarm: giá trị khác 0 nghĩa là đang lỗi.</summary>
    public bool IsAlarm { get; set; }
    public AlarmSeverity AlarmSeverity { get; set; } = AlarmSeverity.Error;

    public string DisplayName => string.IsNullOrWhiteSpace(Description) ? Name : Description;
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
