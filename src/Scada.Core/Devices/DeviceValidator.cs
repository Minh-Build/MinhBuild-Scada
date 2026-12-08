using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Core.Devices;

/// <summary>
/// Kiểm tra cấu hình PLC trước khi lưu: dải chồng lấn, tag ngoài dải, alarm trống...
/// Có lỗi thì không cho lưu.
/// </summary>
public static class DeviceValidator
{
    public const int MaxRangeLength = 8192;
    public const int MaxAlarms = 4096;

    public static List<string> ValidateAll(IReadOnlyList<DeviceConfig> devices)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices)
        {
            if (!string.IsNullOrWhiteSpace(d.Id) && !ids.Add(d.Id.Trim()))
                errors.Add($"Mã PLC '{d.Id}' bị trùng");
            errors.AddRange(Validate(d).Select(e => $"[{(string.IsNullOrWhiteSpace(d.Name) ? d.Id : d.Name)}] {e}"));
        }

        // Hai PLC đang bật không được trùng IP + Port (SCADA sẽ đọc nhầm cùng một PLC)
        var endpoints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices.Where(d => d.Enabled && !d.IsSimulator && IsValidIPv4(d.IpAddress)))
        {
            string key = $"{d.IpAddress.Trim()}:{d.Port}";
            string name = string.IsNullOrWhiteSpace(d.Name) ? d.Id : d.Name;
            if (endpoints.TryGetValue(key, out var other)) errors.Add($"[{name}] IP {key} trùng với {other}");
            else endpoints[key] = name;
        }
        return errors;
    }

    /// <summary>
    /// IPv4 dạng đủ 4 số 0–255 cách nhau dấu chấm (192.168.3.11). Không nhận dạng rút gọn ("127.1"),
    /// số có 0 đứng đầu ("192.168.03.1"), IPv6, 0.0.0.0 và 255.255.255.255.
    /// </summary>
    public static bool IsValidIPv4(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split('.');
        if (parts.Length != 4) return false;
        foreach (var p in parts)
        {
            if (p.Length is 0 or > 3 || !p.All(char.IsAsciiDigit)) return false;
            if (p.Length > 1 && p[0] == '0') return false;
            if (int.Parse(p, System.Globalization.CultureInfo.InvariantCulture) > 255) return false;
        }
        var t = text.Trim();
        return t != "0.0.0.0" && t != "255.255.255.255";
    }

    public static List<string> Validate(DeviceConfig d)
    {
        var errors = new List<string>();
        ValidateConnection(d, errors);

        // ----- Dải dữ liệu -----
        var parsed = new Dictionary<RangeKind, PlcAddress>();
        foreach (var kind in Enum.GetValues<RangeKind>())
        {
            var range = d.GetRange(kind);
            string name = RangeMath.KindName(kind);
            if (!PlcAddress.TryParse(range.Start, out var start))
            {
                errors.Add($"Dải {name}: địa chỉ đầu '{range.Start}' không hợp lệ");
                continue;
            }
            if (!RangeMath.AllowedDevices(kind).Contains(start.Device))
            {
                errors.Add($"Dải {name}: chỉ dùng vùng {string.Join("/", RangeMath.AllowedDevices(kind))} (đang là {start.Device})");
                continue;
            }
            int max = kind == RangeKind.Alarm ? MaxAlarms : MaxRangeLength;
            if (range.Length < 0 || range.Length > max)
                errors.Add($"Dải {name}: độ dài phải từ 0 đến {max}");
            if (range.IntervalMs is < 50 or > 60000)
                errors.Add($"Dải {name}: chu kỳ đọc phải từ 50 đến 60000 ms");
            parsed[kind] = start;
        }

        // Chồng lấn giữa các dải cùng vùng nhớ (B tính theo bit, W tính theo word)
        var spans = parsed
            .Where(p => d.GetRange(p.Key).Length > 0)
            .Select(p => (Kind: p.Key, Device: p.Value.Device, From: p.Value.Number,
                To: p.Value.Number + Occupied(p.Key, p.Value, d.GetRange(p.Key).Length)))
            .ToList();
        for (int i = 0; i < spans.Count; i++)
            for (int j = i + 1; j < spans.Count; j++)
            {
                var a = spans[i];
                var b = spans[j];
                if (a.Device == b.Device && a.From < b.To && b.From < a.To)
                    errors.Add($"Dải {RangeMath.KindName(a.Kind)} và {RangeMath.KindName(b.Kind)} bị chồng lên nhau");
            }

        // ----- Tag -----
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var used = new Dictionary<(RangeKind, int), string>();
        foreach (var t in d.Tags)
        {
            string tagName = string.IsNullOrWhiteSpace(t.Name) ? "(chưa đặt tên)" : t.Name;
            if (string.IsNullOrWhiteSpace(t.Name)) { errors.Add("Có tag chưa đặt tên"); continue; }
            if (!names.Add(t.Name)) { errors.Add($"Tag '{tagName}' bị trùng tên"); continue; }
            if (t.Range == RangeKind.Alarm) { errors.Add($"Tag '{tagName}': không đặt tag trong dải Alarm (dùng danh sách Alarm)"); continue; }
            if (t.IsBitRange != (t.DataType == TagDataType.Bool))
            {
                errors.Add($"Tag '{tagName}': dải {RangeMath.KindName(t.Range)} " +
                    (t.IsBitRange ? "chỉ dùng kiểu Bool" : "không dùng kiểu Bool"));
                continue;
            }
            int length = d.GetRange(t.Range).Length;
            if (t.Offset < 0 || t.Offset + t.Length > length)
            {
                errors.Add($"Tag '{tagName}': vị trí +{t.Offset} nằm ngoài dải {RangeMath.KindName(t.Range)} (độ dài {length})");
                continue;
            }
            if (t.Scale == 0) errors.Add($"Tag '{tagName}': Scale không được bằng 0");
            if (t.DataType == TagDataType.String && t.Chars is < 1 or > 128)
                errors.Add($"Tag '{tagName}': số ký tự (Chars) phải từ 1 đến 128");
            if (t.Min is { } min && t.Max is { } maxV && min > maxV) errors.Add($"Tag '{tagName}': Min lớn hơn Max");
            for (int k = 0; k < t.Length; k++)
            {
                if (used.TryGetValue((t.Range, t.Offset + k), out var other))
                    errors.Add($"Tag '{tagName}' trùng vị trí với tag '{other}' (dải {RangeMath.KindName(t.Range)} +{t.Offset + k})");
                else
                    used[(t.Range, t.Offset + k)] = tagName;
            }
        }

        // Heartbeat nằm trong dải Ghi Word, không trùng tag
        if (d.HeartbeatOffset >= 0)
        {
            if (d.HeartbeatOffset >= d.WriteWord.Length)
                errors.Add($"Heartbeat +{d.HeartbeatOffset} nằm ngoài dải Ghi Word");
            else if (used.TryGetValue((RangeKind.WriteWord, d.HeartbeatOffset), out var other))
                errors.Add($"Heartbeat +{d.HeartbeatOffset} trùng vị trí với tag '{other}'");
        }

        // Heartbeat PLC nằm trong dải Đọc Word
        if (d.PlcHeartbeatOffset >= 0)
        {
            if (d.PlcHeartbeatOffset >= d.ReadWord.Length)
                errors.Add($"Heartbeat PLC +{d.PlcHeartbeatOffset} nằm ngoài dải Đọc Word");
            if (d.PlcHeartbeatTimeoutMs is < 1000 or > 60000)
                errors.Add("Thời gian chờ heartbeat PLC phải từ 1000 đến 60000 ms");
        }

        // ----- Alarm -----
        var numbers = new HashSet<int>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in d.Alarms)
        {
            if (!numbers.Add(a.No)) errors.Add($"Alarm số {a.No} bị trùng");
            if (!string.IsNullOrWhiteSpace(a.Code) && !codes.Add(a.Code.Trim())) errors.Add($"Mã alarm '{a.Code}' bị trùng");
            if (a.No < 0 || a.No >= d.Alarm.Length) errors.Add($"Alarm số {a.No} nằm ngoài dải Alarm (0 – {d.Alarm.Length - 1})");
            if (string.IsNullOrWhiteSpace(a.Text)) errors.Add($"Alarm số {a.No} chưa có nội dung");
        }

        return errors;
    }

    private static void ValidateConnection(DeviceConfig d, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(d.Id)) errors.Add("Chưa có mã PLC");
        if (string.IsNullOrWhiteSpace(d.Name)) errors.Add("Chưa có tên PLC");
        if (d.IsSimulator) return;
        if (!string.Equals(d.Type, DeviceConfig.TypeMitsubishiMc, StringComparison.OrdinalIgnoreCase))
            errors.Add($"Loại PLC '{d.Type}' chưa hỗ trợ");
        if (!IsValidIPv4(d.IpAddress)) errors.Add($"IP '{d.IpAddress}' không hợp lệ (cần dạng 192.168.3.11)");
        if (d.Port is < 1 or > 65535) errors.Add("Port phải từ 1 đến 65535");
        if (d.TimeoutMs is < 100 or > 60000) errors.Add("Timeout phải từ 100 đến 60000 ms");
    }

    /// <summary>Số điểm chiếm trong vùng nhớ (B: bit, W: word).</summary>
    private static int Occupied(RangeKind kind, PlcAddress start, int length) =>
        start.IsBitDevice ? length : RangeMath.WordCount(kind, length);
}
