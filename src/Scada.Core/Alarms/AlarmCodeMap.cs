using Scada.Core.Devices;

namespace Scada.Core.Alarms;

/// <summary>Tìm Mã alarm của một bản ghi: "PLC1/A5" → mã người dùng đặt; "PLC1/CONN" → SYS-01; "PC/PC-03" → PC-03.</summary>
public sealed class AlarmCodeMap
{
    private readonly Dictionary<string, string> _codes = new(StringComparer.OrdinalIgnoreCase);

    public AlarmCodeMap(IEnumerable<DeviceConfig> devices)
    {
        foreach (var d in devices)
            foreach (var a in d.Alarms)
                if (!string.IsNullOrWhiteSpace(a.Code)) _codes[$"{d.Id}/A{a.No}"] = a.Code.Trim();
    }

    public string CodeOf(AlarmRecord record) =>
        _codes.GetValueOrDefault(record.TagName) ?? SystemAlarms.CodeFromKey(record.TagName) ?? "";
}
