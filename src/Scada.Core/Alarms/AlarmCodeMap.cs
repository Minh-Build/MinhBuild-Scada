using Scada.Core.Devices;

namespace Scada.Core.Alarms;

/// <summary>Tìm Mã alarm của một bản ghi alarm ("PLC1/A5" → mã của alarm bit 5 trạm PLC1). Alarm hệ thống không có mã.</summary>
public sealed class AlarmCodeMap
{
    private readonly Dictionary<string, string> _codes = new(StringComparer.OrdinalIgnoreCase);

    public AlarmCodeMap(IEnumerable<DeviceConfig> devices)
    {
        foreach (var d in devices)
            foreach (var a in d.Alarms)
                if (!string.IsNullOrWhiteSpace(a.Code)) _codes[$"{d.Id}/A{a.No}"] = a.Code.Trim();
    }

    public string CodeOf(AlarmRecord record) => _codes.GetValueOrDefault(record.TagName) ?? "";
}
