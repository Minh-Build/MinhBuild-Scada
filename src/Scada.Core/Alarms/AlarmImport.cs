using Scada.Core.Devices;
using Scada.Core.Tags;

namespace Scada.Core.Alarms;

/// <summary>Một dòng đọc từ file Excel danh sách Alarm (chưa kiểm tra).</summary>
public sealed record AlarmFileRow(int RowNo, string Code, string Bit, string Text, string Severity, string Causes, string Steps);

/// <summary>Nội dung file Excel danh sách Alarm của một trạm.</summary>
public sealed record AlarmFile(string StationId, IReadOnlyList<AlarmFileRow> Rows, IReadOnlyList<string> Errors);

public enum AlarmChangeKind { Add, Edit, Delete, Error }

/// <summary>Một thay đổi hiện trong hộp "Nhập danh sách Alarm từ Excel".</summary>
public sealed record AlarmChange(AlarmChangeKind Kind, string Code, string Bit, string Text, string Guide, string Error, bool IsSystem = false)
{
    public string KindText => Kind switch
    {
        AlarmChangeKind.Add => "Thêm",
        AlarmChangeKind.Edit => "Sửa",
        AlarmChangeKind.Delete => "Xóa",
        _ => "Lỗi",
    };
}

/// <summary>Kết quả so sánh file với danh sách hiện tại.</summary>
public sealed class AlarmImportPlan
{
    public List<AlarmChange> Changes { get; } = [];

    /// <summary>Lỗi chung của file (sai trạm, thiếu cột...).</summary>
    public List<string> FileErrors { get; } = [];

    /// <summary>Danh sách alarm mới sau khi áp dụng (chỉ dùng khi không có lỗi).</summary>
    public List<AlarmDefinition> Result { get; } = [];

    /// <summary>Hướng dẫn alarm hệ thống thay đổi (chỉ Nguyên nhân / Cách xử lý).</summary>
    public List<AlarmDefinition> SystemUpdates { get; } = [];

    /// <summary>Có thay đổi alarm người dùng (thêm / sửa / xóa) → phải áp dụng lại cấu hình PLC.</summary>
    public bool HasUserChanges => Changes.Any(c => c.Kind != AlarmChangeKind.Error && !c.IsSystem);

    public int Count(AlarmChangeKind kind) => Changes.Count(c => c.Kind == kind);
    public bool HasErrors => FileErrors.Count > 0 || Changes.Any(c => c.Kind == AlarmChangeKind.Error);
    public bool HasChanges => Changes.Any(c => c.Kind != AlarmChangeKind.Error);
    public bool CanApply => !HasErrors && HasChanges;
}

/// <summary>
/// So sánh file Excel với danh sách Alarm hiện tại của trạm. Alarm nhận ra theo Mã
/// (alarm cũ chưa có mã thì nhận theo Bit). Dòng không có trong file = Xóa.
/// </summary>
public static class AlarmImportPlanner
{
    public static string GuideText(int steps) => steps > 0 ? $"{steps} bước" : "—";

    public const string SystemBit = "SYS";

    /// <summary>Trạm PLC, hướng dẫn hệ thống mặc định.</summary>
    public static AlarmImportPlan Plan(DeviceConfig device, AlarmFile file, string user, DateTime now) =>
        Plan(device.Id, device.Alarm.Length, device.Alarms,
            SystemAlarms.For(SystemAlarmScope.Station).Select(SystemAlarms.DefaultGuide).ToList(), file, user, now);

    /// <summary>
    /// scopeId: mã trạm hoặc "PC". alarmLength = 0: không có alarm người dùng (Máy tính SCADA).
    /// Dòng hệ thống (Bit = SYS): chỉ lấy Nguyên nhân + Cách xử lý; thiếu dòng không tính là Xóa.
    /// </summary>
    public static AlarmImportPlan Plan(string scopeId, int alarmLength, IReadOnlyList<AlarmDefinition> userAlarms,
        IReadOnlyList<AlarmDefinition> systemGuides, AlarmFile file, string user, DateTime now)
    {
        var plan = new AlarmImportPlan();
        plan.FileErrors.AddRange(file.Errors);
        if (!string.IsNullOrWhiteSpace(file.StationId) && !string.Equals(file.StationId.Trim(), scopeId, StringComparison.OrdinalIgnoreCase))
            plan.FileErrors.Add($"File của trạm {file.StationId}, không phải {scopeId}");
        if (plan.FileErrors.Count > 0) return plan;

        int length = alarmLength;
        var device = new { Alarms = userAlarms };
        var sysByCode = systemGuides.ToDictionary(g => g.Code, StringComparer.OrdinalIgnoreCase);
        var byCode = device.Alarms.Where(a => !string.IsNullOrWhiteSpace(a.Code))
            .GroupBy(a => a.Code.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var noCodeByBit = device.Alarms.Where(a => string.IsNullOrWhiteSpace(a.Code))
            .GroupBy(a => a.No).ToDictionary(g => g.Key, g => g.First());
        var matched = new HashSet<AlarmDefinition>();
        var codeRow = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var bitRow = new Dictionary<int, int>();

        foreach (var row in file.Rows)
        {
            var errors = new List<string>();
            var code = row.Code.Trim();
            var text = row.Text.Trim();

            // ----- Dòng alarm hệ thống -----
            bool sysBit = string.Equals(row.Bit.Trim(), SystemBit, StringComparison.OrdinalIgnoreCase);
            if (sysBit || SystemAlarms.IsReservedCode(code))
            {
                if (!sysBit || !sysByCode.TryGetValue(code, out var oldSys))
                    errors.Add($"Mã {(code.Length > 0 ? code : "trống")}: mã SYS- / PC- dành cho alarm hệ thống, Bit phải là SYS");
                else if (codeRow.TryGetValue(code, out var firstSys)) errors.Add($"Mã trùng dòng {firstSys}");
                if (errors.Count > 0)
                {
                    plan.Changes.Add(new AlarmChange(AlarmChangeKind.Error, code, row.Bit.Trim(), text, "",
                        $"Dòng {row.RowNo}: " + string.Join(" · ", errors), true));
                    continue;
                }
                codeRow[code] = row.RowNo;
                var sys = sysByCode[code];
                var g = new AlarmDefinition
                {
                    Code = sys.Code, No = -1, Text = sys.Text, Severity = sys.Severity,
                    Causes = AlarmDefinition.SplitLines(row.Causes), Steps = AlarmDefinition.SplitLines(row.Steps),
                    GuideEditedBy = user, GuideEditedAt = now, GuideEditedVia = "Excel",
                };
                if (!sys.SameGuide(g))
                {
                    plan.SystemUpdates.Add(g);
                    plan.Changes.Add(new AlarmChange(AlarmChangeKind.Edit, sys.Code, SystemBit, sys.Text, GuideText(g.Steps.Count), "", true));
                }
                continue;
            }
            if (length <= 0)
            {
                plan.Changes.Add(new AlarmChange(AlarmChangeKind.Error, code, row.Bit.Trim(), text, "",
                    $"Dòng {row.RowNo}: Máy tính SCADA chỉ có alarm hệ thống"));
                continue;
            }
            if (code.Length == 0) errors.Add("Chưa có mã");
            else if (codeRow.TryGetValue(code, out var firstCode)) errors.Add($"Mã trùng dòng {firstCode}");
            else codeRow[code] = row.RowNo;

            int no = -1;
            if (!int.TryParse(row.Bit.Trim(), out no)) errors.Add($"Bit '{row.Bit}' không phải số");
            else if (no < 0 || no >= length) errors.Add($"Bit {no} ngoài dải Alarm (0–{length - 1})");
            else if (bitRow.TryGetValue(no, out var firstBit)) errors.Add($"Bit trùng dòng {firstBit}");
            else bitRow[no] = row.RowNo;

            if (text.Length == 0) errors.Add("Chưa có nội dung");
            var severity = AlarmSeverity.Error;
            if (row.Severity.Trim().Length > 0 && !AlarmDefinition.TryParseSeverity(row.Severity, out severity))
                errors.Add($"Mức độ '{row.Severity}' phải là Heavy hoặc Light");

            var steps = AlarmDefinition.SplitLines(row.Steps);
            if (errors.Count > 0)
            {
                plan.Changes.Add(new AlarmChange(AlarmChangeKind.Error, code, row.Bit.Trim(), text, GuideText(steps.Count),
                    $"Dòng {row.RowNo}: " + string.Join(" · ", errors)));
                continue;
            }

            var def = new AlarmDefinition
            {
                Code = code, No = no, Text = text, Severity = severity,
                Causes = AlarmDefinition.SplitLines(row.Causes), Steps = steps,
            };
            AlarmDefinition? old = byCode.GetValueOrDefault(code) ?? (noCodeByBit.TryGetValue(no, out var b) && !matched.Contains(b) ? b : null);
            if (old is not null) matched.Add(old);

            bool guideChanged = old is null || !old.SameGuide(def);
            if (guideChanged && def.HasGuide) { def.GuideEditedBy = user; def.GuideEditedAt = now; def.GuideEditedVia = "Excel"; }
            else if (old is not null && !guideChanged) { def.GuideEditedBy = old.GuideEditedBy; def.GuideEditedAt = old.GuideEditedAt; def.GuideEditedVia = old.GuideEditedVia; }
            plan.Result.Add(def);

            bool changed = old is null || old.Code != def.Code || old.No != def.No || old.Text != def.Text
                           || old.Severity != def.Severity || guideChanged;
            if (changed)
                plan.Changes.Add(new AlarmChange(old is null ? AlarmChangeKind.Add : AlarmChangeKind.Edit,
                    code, no.ToString(), text, GuideText(steps.Count), ""));
        }

        foreach (var old in device.Alarms.Where(a => !matched.Contains(a)).OrderBy(a => a.No))
            plan.Changes.Add(new AlarmChange(AlarmChangeKind.Delete, old.Code, old.No.ToString(), old.Text, "—", ""));

        var ordered = plan.Changes.OrderBy(c => Order(c.Kind)).ToList();   // OrderBy giữ thứ tự dòng trong cùng loại
        plan.Changes.Clear();
        plan.Changes.AddRange(ordered);
        plan.Result.Sort((a, b) => a.No.CompareTo(b.No));
        return plan;
    }

    private static int Order(AlarmChangeKind k) => k switch
    {
        AlarmChangeKind.Edit => 0, AlarmChangeKind.Add => 1, AlarmChangeKind.Delete => 2, _ => 3,
    };
}
