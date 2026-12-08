using System.Text.Json.Serialization;
using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Core.Devices;

/// <summary>Các dải dữ liệu giao tiếp PC ↔ PLC.</summary>
public enum RangeKind
{
    ReadBit,    // PLC → PC, vùng B
    WriteBit,   // PC → PLC, vùng B
    ReadWord,   // PLC → PC, vùng W
    WriteWord,  // PC → PLC, vùng W
    Alarm,      // PLC → PC, vùng B (1 alarm/bit) hoặc W (16 alarm/word)
}

/// <summary>Một dải dữ liệu liên tục trong PLC.</summary>
public sealed class DataRange
{
    /// <summary>Địa chỉ đầu dải, ví dụ "B0", "W100" (B và W đánh số hex).</summary>
    public string Start { get; set; } = "W0";

    /// <summary>Độ dài: số bit (dải Bit), số word (dải Word), số alarm (dải Alarm).</summary>
    public int Length { get; set; } = 256;

    /// <summary>Chu kỳ đọc (ms). Dải nhanh: 100–200, vừa: 500–1000, chậm: 5000.</summary>
    public int IntervalMs { get; set; } = 500;

    public DataRange Clone() => (DataRange)MemberwiseClone();
}

/// <summary>
/// Định nghĩa một alarm: mã do người dùng đặt, số thứ tự (bit) trong dải Alarm, nội dung, mức độ và hướng dẫn xử lý.
/// Địa chỉ PLC không lưu ở đây: tính từ dải Alarm (Cài đặt → Truyền thông) + No.
/// </summary>
public sealed class AlarmDefinition
{
    /// <summary>Mã alarm do người dùng đặt trong Excel, ví dụ "ES-001". Không trùng trong một trạm.</summary>
    public string Code { get; set; } = "";
    public int No { get; set; }
    public string Text { get; set; } = "";

    /// <summary>Error = Heavy, Warning = Light.</summary>
    public AlarmSeverity Severity { get; set; } = AlarmSeverity.Error;

    /// <summary>Nguyên nhân có thể (mỗi phần tử một ý).</summary>
    public List<string> Causes { get; set; } = [];

    /// <summary>Các bước xử lý theo thứ tự.</summary>
    public List<string> Steps { get; set; } = [];

    /// <summary>Lần sửa hướng dẫn gần nhất: người, thời điểm, cách sửa ("Excel" / "SCADA").</summary>
    public string GuideEditedBy { get; set; } = "";
    public DateTime? GuideEditedAt { get; set; }
    public string GuideEditedVia { get; set; } = "";

    [JsonIgnore] public bool HasGuide => Steps.Count > 0 || Causes.Count > 0;

    public AlarmDefinition Clone()
    {
        var copy = (AlarmDefinition)MemberwiseClone();
        copy.Causes = [.. Causes];
        copy.Steps = [.. Steps];
        return copy;
    }

    /// <summary>Hướng dẫn giống nhau (so sánh từng dòng).</summary>
    public bool SameGuide(AlarmDefinition other) => Causes.SequenceEqual(other.Causes) && Steps.SequenceEqual(other.Steps);

    /// <summary>Heavy (Error) hoặc Light (Warning, Info).</summary>
    public static string SeverityName(AlarmSeverity severity) => severity == AlarmSeverity.Error ? "Heavy" : "Light";

    /// <summary>Đọc "Heavy"/"Light" (chấp nhận cả Error/Warning/Info cũ).</summary>
    public static bool TryParseSeverity(string text, out AlarmSeverity severity)
    {
        switch (text.Trim().ToUpperInvariant())
        {
            case "HEAVY": case "ERROR": severity = AlarmSeverity.Error; return true;
            case "LIGHT": case "WARNING": case "INFO": severity = AlarmSeverity.Warning; return true;
            default: severity = AlarmSeverity.Error; return false;
        }
    }

    /// <summary>Tách nội dung ô nhiều dòng thành danh sách, bỏ dòng trống và số thứ tự đầu dòng ("1." "2)" "-" "•").</summary>
    public static List<string> SplitLines(string? text) =>
        (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(CleanLine).Where(l => l.Length > 0).ToList();

    private static string CleanLine(string line)
    {
        var l = line.Trim();
        int i = 0;
        while (i < l.Length && char.IsDigit(l[i])) i++;
        if (i > 0 && i < l.Length && (l[i] == '.' || l[i] == ')')) l = l[(i + 1)..].TrimStart();
        else if (l.StartsWith('-') || l.StartsWith('•') || l.StartsWith('*')) l = l[1..].TrimStart();
        return l;
    }
}

/// <summary>Cấu hình một PLC: kết nối, các dải dữ liệu, tag và alarm. Lưu trong config/plcs.json.</summary>
public sealed class DeviceConfig
{
    public const string TypeSimulator = "Simulator";
    public const string TypeMitsubishiMc = "MitsubishiMC";

    public string Id { get; set; } = "PLC1";
    public string Name { get; set; } = "PLC 1";

    /// <summary>Công đoạn của trạm, ví dụ "Cắt Laser". Thẻ trạm hiện "Tên – Công đoạn".</summary>
    public string Process { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>Simulator (mô phỏng) hoặc MitsubishiMC (MC Protocol 3E binary, TCP).</summary>
    public string Type { get; set; } = TypeSimulator;
    public string IpAddress { get; set; } = "192.168.3.39";
    public int Port { get; set; } = 5000;
    public int TimeoutMs { get; set; } = 2000;
    public int ReconnectDelayMs { get; set; } = 3000;

    /// <summary>Vị trí word heartbeat trong dải Ghi Word (PC tăng mỗi chu kỳ). -1 = tắt.</summary>
    public int HeartbeatOffset { get; set; }
    public int HeartbeatIntervalMs { get; set; } = 1000;

    /// <summary>
    /// Vị trí word heartbeat PLC trong dải Đọc Word (PLC tự tăng mỗi giây, ví dụ SM412 → INCP).
    /// Giá trị không đổi quá PlcHeartbeatTimeoutMs = mất kết nối (kể cả khi PLC STOP mà mạng vẫn thông). -1 = không dùng.
    /// </summary>
    public int PlcHeartbeatOffset { get; set; } = -1;
    public int PlcHeartbeatTimeoutMs { get; set; } = 3000;

    /// <summary>Tag hiển thị trên thẻ trạm ở trang Tổng quan.</summary>
    public StationCardTags Card { get; set; } = new();

    public DataRange ReadBit { get; set; } = new() { Start = "B0", Length = 256, IntervalMs = 200 };
    public DataRange WriteBit { get; set; } = new() { Start = "B100", Length = 256, IntervalMs = 500 };
    public DataRange ReadWord { get; set; } = new() { Start = "W0", Length = 256, IntervalMs = 500 };
    public DataRange WriteWord { get; set; } = new() { Start = "W100", Length = 128, IntervalMs = 1000 };
    public DataRange Alarm { get; set; } = new() { Start = "W200", Length = 256, IntervalMs = 200 };

    public List<TagDefinition> Tags { get; set; } = [];
    public List<AlarmDefinition> Alarms { get; set; } = [];

    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Process) ? Name : $"{Name} – {Process}";

    [JsonIgnore] public bool IsSimulator => string.Equals(Type, TypeSimulator, StringComparison.OrdinalIgnoreCase);

    public DataRange GetRange(RangeKind kind) => kind switch
    {
        RangeKind.ReadBit => ReadBit,
        RangeKind.WriteBit => WriteBit,
        RangeKind.ReadWord => ReadWord,
        RangeKind.WriteWord => WriteWord,
        RangeKind.Alarm => Alarm,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public DeviceConfig Clone()
    {
        var copy = (DeviceConfig)MemberwiseClone();
        copy.ReadBit = ReadBit.Clone();
        copy.WriteBit = WriteBit.Clone();
        copy.ReadWord = ReadWord.Clone();
        copy.WriteWord = WriteWord.Clone();
        copy.Alarm = Alarm.Clone();
        copy.Tags = Tags.Select(t => t.Clone()).ToList();
        copy.Alarms = Alarms.Select(a => a.Clone()).ToList();
        copy.Card = Card.Clone();
        return copy;
    }
}

/// <summary>Tên tag dùng cho thẻ trạm. Để trống = không hiện mục đó.</summary>
public sealed class StationCardTags
{
    /// <summary>Bit ON = đang AUTO, OFF = không AUTO (MANUAL).</summary>
    public string AutoTag { get; set; } = "AutoMode";
    public string InTag { get; set; } = "CountIn";
    public string OutTag { get; set; } = "CountOut";
    public string CycleTag { get; set; } = "CycleTime";
    public string AvailabilityTag { get; set; } = "Availability";
    public string ModelTag { get; set; } = "Model";

    /// <summary>Tọa độ đầu cắt (mm) để vẽ đường cắt. Để trống = không có khung mô phỏng.</summary>
    public string PosXTag { get; set; } = "PosX";
    public string PosYTag { get; set; } = "PosY";

    /// <summary>Kích thước vùng làm việc (mm) cho khung mô phỏng.</summary>
    public double AreaWidthMm { get; set; } = 600;
    public double AreaHeightMm { get; set; } = 400;

    public StationCardTags Clone() => (StationCardTags)MemberwiseClone();
}

/// <summary>Tính địa chỉ PLC thực tế của tag/alarm từ dải.</summary>
public static class RangeMath
{
    public static bool IsBitRange(RangeKind kind) => kind is RangeKind.ReadBit or RangeKind.WriteBit;

    /// <summary>Vùng nhớ cho phép của dải.</summary>
    public static PlcDeviceType[] AllowedDevices(RangeKind kind) => kind switch
    {
        RangeKind.ReadBit or RangeKind.WriteBit => [PlcDeviceType.B],
        RangeKind.ReadWord or RangeKind.WriteWord => [PlcDeviceType.W],
        _ => [PlcDeviceType.B, PlcDeviceType.W],
    };

    public static string KindName(RangeKind kind) => kind switch
    {
        RangeKind.ReadBit => "Đọc Bit",
        RangeKind.WriteBit => "Ghi Bit",
        RangeKind.ReadWord => "Đọc Word",
        RangeKind.WriteWord => "Ghi Word",
        RangeKind.Alarm => "Alarm",
        _ => kind.ToString(),
    };

    /// <summary>Đơn vị của Length: "bit", "word" hoặc "alarm".</summary>
    public static string LengthUnit(RangeKind kind) => kind switch
    {
        RangeKind.ReadBit or RangeKind.WriteBit => "bit",
        RangeKind.Alarm => "alarm",
        _ => "word",
    };

    /// <summary>Số word phải đọc để lấy hết dải.</summary>
    public static int WordCount(RangeKind kind, int length) =>
        kind == RangeKind.Alarm || IsBitRange(kind) ? (length + 15) / 16 : length;

    /// <summary>Địa chỉ cuối của dải (để hiển thị).</summary>
    public static string EndAddress(RangeKind kind, PlcAddress start, int length)
    {
        if (length <= 0) return "";
        if (kind == RangeKind.Alarm && !start.IsBitDevice)
            return start.Offset((length - 1) / 16) + "." + ((length - 1) % 16).ToString("X");
        return start.Offset(length - 1).ToString();
    }

    /// <summary>Địa chỉ của tag (ví dụ "B12", "W10", "W20–W21").</summary>
    public static string TagAddress(PlcAddress start, TagDefinition tag)
    {
        var first = start.Offset(tag.Offset);
        return tag.Length > 1 ? $"{first}–{start.Offset(tag.Offset + tag.Length - 1)}" : first.ToString();
    }

    /// <summary>Địa chỉ của alarm số no (ví dụ "B305" hoặc "W200.5").</summary>
    public static string AlarmAddress(PlcAddress start, int no) =>
        start.IsBitDevice ? start.Offset(no).ToString() : $"{start.Offset(no / 16)}.{no % 16:X}";
}
