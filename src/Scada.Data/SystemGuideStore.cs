using Scada.Core.Alarms;
using Scada.Core.Devices;

namespace Scada.Data;

/// <summary>
/// Hướng dẫn xử lý của alarm hệ thống, lưu ở config/system_guides.json theo "trạm" (mã PLC hoặc "PC").
/// Chưa sửa thì dùng hướng dẫn mặc định. Mã, nội dung, mức độ luôn lấy từ danh mục SystemAlarms.
/// </summary>
public sealed class SystemGuideStore
{
    private readonly string _path;
    private Dictionary<string, List<AlarmDefinition>> _data;

    public SystemGuideStore(string path)
    {
        _path = path;
        _data = File.Exists(path)
            ? JsonFile.Load<Dictionary<string, List<AlarmDefinition>>>(path)
            : [];
        _data = new Dictionary<string, List<AlarmDefinition>>(_data, StringComparer.OrdinalIgnoreCase);
    }

    public static SystemAlarmScope ScopeOf(string scopeId) =>
        string.Equals(scopeId, SystemAlarms.PcScope, StringComparison.OrdinalIgnoreCase) ? SystemAlarmScope.Pc : SystemAlarmScope.Station;

    /// <summary>Danh sách alarm hệ thống của trạm (bản sao), kèm hướng dẫn hiện tại.</summary>
    public List<AlarmDefinition> Get(string scopeId)
    {
        _data.TryGetValue(scopeId, out var saved);
        var result = new List<AlarmDefinition>();
        foreach (var def in SystemAlarms.For(ScopeOf(scopeId)))
        {
            var g = SystemAlarms.DefaultGuide(def);
            if (saved?.FirstOrDefault(s => string.Equals(s.Code, def.Code, StringComparison.OrdinalIgnoreCase)) is { } s)
            {
                g.Causes = [.. s.Causes];
                g.Steps = [.. s.Steps];
                g.GuideEditedBy = s.GuideEditedBy;
                g.GuideEditedAt = s.GuideEditedAt;
                g.GuideEditedVia = s.GuideEditedVia;
            }
            result.Add(g);
        }
        return result;
    }

    /// <summary>Lưu hướng dẫn mới cho các mã (chỉ lấy Nguyên nhân, Cách xử lý, dấu sửa).</summary>
    public void Set(string scopeId, IEnumerable<AlarmDefinition> guides)
    {
        if (!_data.TryGetValue(scopeId, out var list)) _data[scopeId] = list = [];
        foreach (var g in guides)
        {
            if (SystemAlarms.Find(g.Code) is not { } def || def.Scope != ScopeOf(scopeId)) continue;
            list.RemoveAll(x => string.Equals(x.Code, def.Code, StringComparison.OrdinalIgnoreCase));
            list.Add(new AlarmDefinition
            {
                Code = def.Code, No = -1, Text = def.Text, Severity = def.Severity,
                Causes = [.. g.Causes], Steps = [.. g.Steps],
                GuideEditedBy = g.GuideEditedBy, GuideEditedAt = g.GuideEditedAt, GuideEditedVia = g.GuideEditedVia,
            });
        }
        JsonFile.Save(_path, _data);
    }
}
