using System.Globalization;
using ClosedXML.Excel;
using Scada.Core.Alarms;
using Scada.Core.History;
using Scada.Core.Plc;
using Scada.Core.Tags;

namespace Scada.Data;

public sealed record TagImportResult(List<TagDefinition> Tags, List<string> Errors);

/// <summary>Nhập/xuất Excel (.xlsx) bằng ClosedXML. Không cần cài Microsoft Excel.</summary>
public static class ExcelService
{
    private const string DateTimeFormat = "yyyy-mm-dd hh:mm:ss";

    private static readonly string[] TagColumns =
    [
        "Name", "Address", "DataType", "Unit", "Scale", "Description", "Group",
        "Writable", "Dashboard", "Log", "IsAlarm", "AlarmSeverity", "Decimals",
    ];

    // ---------------- Danh sách tag ----------------

    public static void ExportTagList(string path, IEnumerable<TagDefinition> tags)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Tags");
        WriteHeader(ws, TagColumns);

        int row = 2;
        foreach (var t in tags)
        {
            ws.Cell(row, 1).Value = t.Name;
            ws.Cell(row, 2).Value = t.Address;
            ws.Cell(row, 3).Value = t.DataType.ToString();
            ws.Cell(row, 4).Value = t.Unit;
            ws.Cell(row, 5).Value = t.Scale;
            ws.Cell(row, 6).Value = t.Description;
            ws.Cell(row, 7).Value = t.Group;
            ws.Cell(row, 8).Value = t.Writable;
            ws.Cell(row, 9).Value = t.ShowOnDashboard;
            ws.Cell(row, 10).Value = t.LogHistory;
            ws.Cell(row, 11).Value = t.IsAlarm;
            ws.Cell(row, 12).Value = t.AlarmSeverity.ToString();
            if (t.Decimals >= 0) ws.Cell(row, 13).Value = t.Decimals;
            row++;
        }

        // Sheet hướng dẫn
        var help = wb.Worksheets.Add("HuongDan");
        string[] lines =
        [
            "Name: tên tag, duy nhất, không dấu (vd: CountOK)",
            "Address: địa chỉ PLC (vd: D100, M10, X1F)",
            "DataType: Bool / Int16 / Int32 / Float",
            "Scale: hệ số nhân (vd 0.01 = 2 số lẻ), mặc định 1",
            "Writable / Dashboard / Log / IsAlarm: TRUE hoặc FALSE",
            "AlarmSeverity: Info / Warning / Error",
            "Decimals: số chữ số lẻ khi hiển thị, để trống = tự động",
        ];
        for (int i = 0; i < lines.Length; i++) help.Cell(i + 1, 1).Value = lines[i];
        help.Column(1).Width = 70;

        ws.Columns().AdjustToContents();
        wb.SaveAs(path);
    }

    public static TagImportResult ImportTagList(string path, bool xyOctal = false)
    {
        var tags = new List<TagDefinition>();
        var errors = new List<string>();

        using var wb = new XLWorkbook(path);
        var ws = wb.Worksheets.First();

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var header = ws.Row(1);
        int lastColumn = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (int c = 1; c <= lastColumn; c++)
        {
            var name = header.Cell(c).GetString().Trim();
            if (name.Length > 0) columns[name] = c;
        }
        if (!columns.ContainsKey("Name") || !columns.ContainsKey("Address"))
        {
            errors.Add("Dòng 1 phải có cột 'Name' và 'Address'");
            return new TagImportResult(tags, errors);
        }

        string Text(IXLRow r, string column) =>
            columns.TryGetValue(column, out var c) ? r.Cell(c).GetString().Trim() : "";

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (int rowNo = 2; rowNo <= lastRow; rowNo++)
        {
            var r = ws.Row(rowNo);
            var name = Text(r, "Name");
            var address = Text(r, "Address");
            if (name.Length == 0 && address.Length == 0) continue;

            string where = $"Dòng {rowNo}";
            if (name.Length == 0) { errors.Add($"{where}: thiếu Name"); continue; }
            if (!names.Add(name)) { errors.Add($"{where}: tên '{name}' bị trùng"); continue; }
            if (!PlcAddress.TryParse(address, out var plcAddress, xyOctal)) { errors.Add($"{where}: địa chỉ '{address}' không hợp lệ"); continue; }

            var typeText = Text(r, "DataType");
            TagDataType type;
            if (typeText.Length == 0) type = plcAddress.IsBitDevice ? TagDataType.Bool : TagDataType.Int16;
            else if (!Enum.TryParse(typeText, true, out type)) { errors.Add($"{where}: DataType '{typeText}' không hợp lệ"); continue; }
            if (plcAddress.IsBitDevice && type != TagDataType.Bool) { errors.Add($"{where}: vùng bit {address} chỉ dùng kiểu Bool"); continue; }

            double scale = 1;
            var scaleText = Text(r, "Scale");
            if (scaleText.Length > 0 && !TryParseDouble(scaleText, out scale)) { errors.Add($"{where}: Scale '{scaleText}' không hợp lệ"); continue; }
            if (scale == 0) { errors.Add($"{where}: Scale không được bằng 0"); continue; }

            var severityText = Text(r, "AlarmSeverity");
            var severity = AlarmSeverity.Error;
            if (severityText.Length > 0 && !Enum.TryParse(severityText, true, out severity)) { errors.Add($"{where}: AlarmSeverity '{severityText}' không hợp lệ"); continue; }

            int decimals = -1;
            var decimalsText = Text(r, "Decimals");
            if (decimalsText.Length > 0 && (!int.TryParse(decimalsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out decimals) || decimals is < 0 or > 6))
            { errors.Add($"{where}: Decimals '{decimalsText}' phải từ 0 đến 6"); continue; }

            tags.Add(new TagDefinition
            {
                Name = name,
                Address = address.ToUpperInvariant(),
                DataType = type,
                Unit = Text(r, "Unit"),
                Scale = scale,
                Description = Text(r, "Description"),
                Group = Text(r, "Group"),
                Writable = ParseBool(Text(r, "Writable")),
                ShowOnDashboard = ParseBool(Text(r, "Dashboard")),
                LogHistory = ParseBool(Text(r, "Log")),
                IsAlarm = ParseBool(Text(r, "IsAlarm")),
                AlarmSeverity = severity,
                Decimals = decimals,
            });
        }

        return new TagImportResult(tags, errors);
    }

    // ---------------- Lịch sử ----------------

    public static void ExportAlarms(string path, IEnumerable<AlarmRecord> alarms)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Alarm");
        WriteHeader(ws, ["Bắt đầu", "Kết thúc", "Thời gian (s)", "Mức độ", "Nội dung", "Tag", "Xác nhận lúc"]);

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
            ws.Cell(row, 5).Value = a.Text;
            ws.Cell(row, 6).Value = a.TagName;
            if (a.AckTime is { } ack) ws.Cell(row, 7).Value = ack;
            row++;
        }

        ws.Columns(1, 2).Style.DateFormat.Format = DateTimeFormat;
        ws.Column(7).Style.DateFormat.Format = DateTimeFormat;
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
