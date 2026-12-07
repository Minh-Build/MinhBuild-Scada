using System.Globalization;
using ClosedXML.Excel;
using Scada.Core.Alarms;
using Scada.Core.Devices;
using Scada.Core.Security;
using Scada.Core.History;
using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Data;

public sealed record DeviceImportResult(List<TagDefinition> Tags, List<AlarmDefinition> Alarms, List<string> Errors);

/// <summary>Nhập/xuất Excel (.xlsx) bằng ClosedXML. Không cần cài Microsoft Excel.</summary>
public static class ExcelService
{
    private const string DateTimeFormat = "yyyy-mm-dd hh:mm:ss";

    private static readonly string[] TagColumns =
    [
        "Name", "Range", "Offset", "DataType", "Unit", "Scale", "Decimals", "Description", "Group",
        "Dashboard", "Log", "Min", "Max", "WriteLevel", "ButtonMode", "Chars", "Address",
    ];

    private static readonly string[] AlarmColumns = ["No", "Text", "Severity", "Address"];

    // ---------------- Danh sách tag + alarm của 1 PLC ----------------

    public static void ExportDevice(string path, DeviceConfig device)
    {
        using var wb = new XLWorkbook();

        var ws = wb.Worksheets.Add("Tags");
        WriteHeader(ws, TagColumns);
        int row = 2;
        foreach (var t in device.Tags.OrderBy(t => t.Range).ThenBy(t => t.Offset))
        {
            int c = 1;
            ws.Cell(row, c++).Value = t.Name;
            ws.Cell(row, c++).Value = t.Range.ToString();
            ws.Cell(row, c++).Value = t.Offset;
            ws.Cell(row, c++).Value = t.DataType.ToString();
            ws.Cell(row, c++).Value = t.Unit;
            ws.Cell(row, c++).Value = t.Scale;
            if (t.Decimals >= 0) ws.Cell(row, c).Value = t.Decimals;
            c++;
            ws.Cell(row, c++).Value = t.Description;
            ws.Cell(row, c++).Value = t.Group;
            ws.Cell(row, c++).Value = t.ShowOnDashboard;
            ws.Cell(row, c++).Value = t.LogHistory;
            if (t.Min is { } min) ws.Cell(row, c).Value = min;
            c++;
            if (t.Max is { } max) ws.Cell(row, c).Value = max;
            c++;
            ws.Cell(row, c++).Value = t.WriteLevel.ToString();
            ws.Cell(row, c++).Value = t.ButtonMode.ToString();
            if (t.DataType == TagDataType.String) ws.Cell(row, c).Value = t.Chars;
            c++;
            ws.Cell(row, c).Value = PlcAddress.TryParse(device.GetRange(t.Range).Start, out var start)
                ? RangeMath.TagAddress(start, t) : "";
            row++;
        }
        ws.Columns().AdjustToContents();

        var wa = wb.Worksheets.Add("Alarms");
        WriteHeader(wa, AlarmColumns);
        row = 2;
        PlcAddress.TryParse(device.Alarm.Start, out var alarmStart);
        foreach (var a in device.Alarms.OrderBy(a => a.No))
        {
            wa.Cell(row, 1).Value = a.No;
            wa.Cell(row, 2).Value = a.Text;
            wa.Cell(row, 3).Value = a.Severity.ToString();
            wa.Cell(row, 4).Value = RangeMath.AlarmAddress(alarmStart, a.No);
            row++;
        }
        wa.Columns().AdjustToContents();

        var help = wb.Worksheets.Add("HuongDan");
        string[] lines =
        [
            $"PLC: {device.Name} ({device.Id})",
            $"Dải: Đọc Bit {device.ReadBit.Start}, Ghi Bit {device.WriteBit.Start}, Đọc Word {device.ReadWord.Start}, Ghi Word {device.WriteWord.Start}, Alarm {device.Alarm.Start}",
            "Range: ReadBit / WriteBit / ReadWord / WriteWord",
            "Offset: vị trí trong dải, tính từ 0 (dải Bit: số bit; dải Word: số word)",
            "DataType: Bool (dải Bit) / Int16 / Int32 / Float / String (dải Word; Int32, Float chiếm 2 word; String chiếm Chars/2 word)",
            "Chars: số ký tự của tag kiểu String (ví dụ model 20 ký tự = 10 word)",
            "Scale: hệ số nhân (0.01 = 2 số lẻ). Decimals: số lẻ hiển thị, trống = tự động",
            "Dashboard / Log: TRUE hoặc FALSE",
            "Min / Max: giới hạn khi ghi (dải Ghi Word), trống = không giới hạn",
            "WriteLevel: Operator / Engineer / Admin. ButtonMode: Pulse (nhấn nhả) / Toggle (bật tắt)",
            "Cột Address chỉ để xem, không cần nhập",
            "Sheet Alarms: No (số alarm, từ 0), Text (nội dung, bắt buộc), Severity: Info / Warning / Error",
        ];
        for (int i = 0; i < lines.Length; i++) help.Cell(i + 1, 1).Value = lines[i];
        help.Column(1).Width = 100;

        wb.SaveAs(path);
    }

    public static DeviceImportResult ImportDevice(string path)
    {
        var tags = new List<TagDefinition>();
        var alarms = new List<AlarmDefinition>();
        var errors = new List<string>();

        using var wb = new XLWorkbook(path);
        if (wb.Worksheets.TryGetWorksheet("Tags", out var ws)) ImportTags(ws, tags, errors);
        else errors.Add("Không có sheet 'Tags'");
        if (wb.Worksheets.TryGetWorksheet("Alarms", out var wa)) ImportAlarms(wa, alarms, errors);
        else errors.Add("Không có sheet 'Alarms'");

        return new DeviceImportResult(tags, alarms, errors);
    }

    private static void ImportTags(IXLWorksheet ws, List<TagDefinition> tags, List<string> errors)
    {
        var columns = ReadHeader(ws);
        if (!columns.ContainsKey("Name") || !columns.ContainsKey("Range") || !columns.ContainsKey("Offset"))
        {
            errors.Add("Sheet Tags: dòng 1 phải có cột 'Name', 'Range', 'Offset'");
            return;
        }
        string Text(IXLRow r, string column) => columns.TryGetValue(column, out var c) ? r.Cell(c).GetString().Trim() : "";

        int lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int rowNo = 2; rowNo <= lastRow; rowNo++)
        {
            var r = ws.Row(rowNo);
            var name = Text(r, "Name");
            if (name.Length == 0 && Text(r, "Offset").Length == 0) continue;
            string where = $"Tags dòng {rowNo}";

            if (!Enum.TryParse<RangeKind>(Text(r, "Range"), true, out var range) || range == RangeKind.Alarm)
            { errors.Add($"{where}: Range '{Text(r, "Range")}' không hợp lệ"); continue; }
            if (!int.TryParse(Text(r, "Offset"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int offset))
            { errors.Add($"{where}: Offset '{Text(r, "Offset")}' không phải số"); continue; }

            var typeText = Text(r, "DataType");
            TagDataType type;
            if (typeText.Length == 0) type = RangeMath.IsBitRange(range) ? TagDataType.Bool : TagDataType.Int16;
            else if (!Enum.TryParse(typeText, true, out type)) { errors.Add($"{where}: DataType '{typeText}' không hợp lệ"); continue; }

            double scale = 1;
            var scaleText = Text(r, "Scale");
            if (scaleText.Length > 0 && !TryParseDouble(scaleText, out scale)) { errors.Add($"{where}: Scale '{scaleText}' không hợp lệ"); continue; }

            int decimals = -1;
            var decText = Text(r, "Decimals");
            if (decText.Length > 0 && (!int.TryParse(decText, out decimals) || decimals is < 0 or > 6))
            { errors.Add($"{where}: Decimals phải từ 0 đến 6"); continue; }

            double? min = null, max = null;
            if (Text(r, "Min") is { Length: > 0 } minText) { if (TryParseDouble(minText, out var v)) min = v; else { errors.Add($"{where}: Min không hợp lệ"); continue; } }
            if (Text(r, "Max") is { Length: > 0 } maxText) { if (TryParseDouble(maxText, out var v)) max = v; else { errors.Add($"{where}: Max không hợp lệ"); continue; } }

            var level = UserLevel.Operator;
            if (Text(r, "WriteLevel") is { Length: > 0 } lv && !Enum.TryParse(lv, true, out level)) { errors.Add($"{where}: WriteLevel '{lv}' không hợp lệ"); continue; }
            var mode = ButtonMode.Pulse;
            if (Text(r, "ButtonMode") is { Length: > 0 } bm && !Enum.TryParse(bm, true, out mode)) { errors.Add($"{where}: ButtonMode '{bm}' không hợp lệ"); continue; }

            int chars = 16;
            if (Text(r, "Chars") is { Length: > 0 } ch && (!int.TryParse(ch, out chars) || chars is < 1 or > 128))
            { errors.Add($"{where}: Chars phải từ 1 đến 128"); continue; }

            tags.Add(new TagDefinition
            {
                Name = name, Range = range, Offset = offset, DataType = type,
                Unit = Text(r, "Unit"), Scale = scale, Decimals = decimals,
                Description = Text(r, "Description"), Group = Text(r, "Group"),
                ShowOnDashboard = ParseBool(Text(r, "Dashboard")), LogHistory = ParseBool(Text(r, "Log")),
                Min = min, Max = max, WriteLevel = level, ButtonMode = mode, Chars = chars,
            });
        }
    }

    private static void ImportAlarms(IXLWorksheet ws, List<AlarmDefinition> alarms, List<string> errors)
    {
        var columns = ReadHeader(ws);
        if (!columns.ContainsKey("No") || !columns.ContainsKey("Text"))
        {
            errors.Add("Sheet Alarms: dòng 1 phải có cột 'No', 'Text'");
            return;
        }
        string Text(IXLRow r, string column) => columns.TryGetValue(column, out var c) ? r.Cell(c).GetString().Trim() : "";

        int lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int rowNo = 2; rowNo <= lastRow; rowNo++)
        {
            var r = ws.Row(rowNo);
            var noText = Text(r, "No");
            var text = Text(r, "Text");
            if (noText.Length == 0 && text.Length == 0) continue;
            string where = $"Alarms dòng {rowNo}";
            if (!int.TryParse(noText, out int no)) { errors.Add($"{where}: No '{noText}' không phải số"); continue; }
            var severity = AlarmSeverity.Error;
            if (Text(r, "Severity") is { Length: > 0 } sv && !Enum.TryParse(sv, true, out severity))
            { errors.Add($"{where}: Severity '{sv}' không hợp lệ"); continue; }
            alarms.Add(new AlarmDefinition { No = no, Text = text, Severity = severity });
        }
    }

    private static Dictionary<string, int> ReadHeader(IXLWorksheet ws)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int lastColumn = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (int c = 1; c <= lastColumn; c++)
        {
            var name = ws.Row(1).Cell(c).GetString().Trim();
            if (name.Length > 0) columns[name] = c;
        }
        return columns;
    }

    // ---------------- Lịch sử ----------------

    public static void ExportAlarms(string path, IEnumerable<AlarmRecord> alarms)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Alarm");
        WriteHeader(ws, ["Bắt đầu", "Kết thúc", "Thời gian (s)", "Mức độ", "PLC", "Nội dung", "Mã", "Xác nhận lúc", "Người xác nhận"]);

        int row = 2;
        foreach (var a in alarms)
        {
            ws.Cell(row, 1).Value = a.TimeOn;
            if (a.TimeOff is { } off)
            {
                ws.Cell(row, 2).Value = off;
                ws.Cell(row, 3).Value = Math.Round((off - a.TimeOn).TotalSeconds, 1);
            }
            ws.Cell(row, 4).Value = a.Severity.ToString();
            ws.Cell(row, 5).Value = a.Source;
            ws.Cell(row, 6).Value = a.Text;
            ws.Cell(row, 7).Value = a.TagName;
            if (a.AckTime is { } ack) ws.Cell(row, 8).Value = ack;
            ws.Cell(row, 9).Value = a.AckUser;
            row++;
        }

        ws.Columns(1, 2).Style.DateFormat.Format = DateTimeFormat;
        ws.Column(8).Style.DateFormat.Format = DateTimeFormat;
        ws.Columns().AdjustToContents();
        wb.SaveAs(path);
    }

    /// <summary>Xuất dạng bảng: mỗi dòng là một thời điểm, mỗi cột là một tag.</summary>
    public static void ExportTagLog(string path, IReadOnlyList<TagLogRow> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("DuLieu");

        var tagNames = rows.Select(r => r.TagName).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        var columnOf = tagNames.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => x.i + 2);
        WriteHeader(ws, ["Thời gian", .. tagNames]);

        int row = 1;
        DateTime? current = null;
        foreach (var r in rows)
        {
            if (current != r.Time)
            {
                current = r.Time;
                row++;
                ws.Cell(row, 1).Value = r.Time;
            }
            ws.Cell(row, columnOf[r.TagName]).Value = r.Value;
        }

        ws.Column(1).Style.DateFormat.Format = DateTimeFormat;
        ws.Column(1).Width = 21;
        for (int c = 2; c <= tagNames.Count + 1; c++) ws.Column(c).Width = 14;
        wb.SaveAs(path);
    }

    public static void ExportAudit(string path, IEnumerable<AuditEntry> entries)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("NhatKy");
        WriteHeader(ws, ["Thời gian", "Người dùng", "Cấp", "Thao tác", "Chi tiết"]);
        int row = 2;
        foreach (var e in entries)
        {
            ws.Cell(row, 1).Value = e.Time;
            ws.Cell(row, 2).Value = e.User;
            ws.Cell(row, 3).Value = e.Level;
            ws.Cell(row, 4).Value = e.Action;
            ws.Cell(row, 5).Value = e.Detail;
            row++;
        }
        ws.Column(1).Style.DateFormat.Format = DateTimeFormat;
        ws.Columns().AdjustToContents();
        wb.SaveAs(path);
    }

    // ---------------- Tiện ích ----------------

    private static void WriteHeader(IXLWorksheet ws, IReadOnlyList<string> headers)
    {
        for (int c = 0; c < headers.Count; c++) ws.Cell(1, c + 1).Value = headers[c];
        var range = ws.Range(1, 1, 1, Math.Max(1, headers.Count));
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E78");
        ws.SheetView.FreezeRows(1);
    }

    private static bool ParseBool(string text) =>
        text.Trim().ToUpperInvariant() is "TRUE" or "1" or "X" or "YES" or "Y" or "CÓ" or "ON";

    private static bool TryParseDouble(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
        || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
}
