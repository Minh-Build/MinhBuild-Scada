using ClosedXML.Excel;
using Scada.Core.Alarms;
using Scada.Core.Devices;
using Scada.Core.History;

namespace Scada.Data;

/// <summary>Nhập/xuất Excel (.xlsx) bằng ClosedXML. Không cần cài Microsoft Excel.</summary>
public static class ExcelService
{
    private const string DateTimeFormat = "yyyy-mm-dd hh:mm:ss";

    // ---------------- Lịch sử ----------------

    /// <summary>Lịch sử alarm. codeOf: lấy Mã alarm (trống với alarm hệ thống).</summary>
    public static void ExportAlarms(string path, IEnumerable<AlarmRecord> alarms, Func<AlarmRecord, string>? codeOf = null)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Alarm");
        WriteHeader(ws, ["Bắt đầu", "Kết thúc", "Thời gian (s)", "Mức độ", "Trạm", "Mã alarm", "Nội dung", "Xác nhận lúc", "Người xác nhận"]);

        int row = 2;
        foreach (var a in alarms)
        {
            ws.Cell(row, 1).Value = a.TimeOn;
            if (a.TimeOff is { } off)
            {
                ws.Cell(row, 2).Value = off;
                ws.Cell(row, 3).Value = Math.Round((off - a.TimeOn).TotalSeconds, 1);
            }
            ws.Cell(row, 4).Value = AlarmDefinition.SeverityName(a.Severity);
            ws.Cell(row, 5).Value = a.Source;
            ws.Cell(row, 6).Value = codeOf?.Invoke(a) ?? "";
            ws.Cell(row, 7).Value = a.Text;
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
        WriteHeader(ws, ["Thời gian", "Tên đăng nhập", "Người thao tác", "Cấp", "Thao tác", "Chi tiết"]);
        int row = 2;
        foreach (var e in entries)
        {
            ws.Cell(row, 1).Value = e.Time;
            ws.Cell(row, 2).Value = e.User;
            ws.Cell(row, 3).Value = e.Name;
            ws.Cell(row, 4).Value = e.Level;
            ws.Cell(row, 5).Value = e.Action;
            ws.Cell(row, 6).Value = e.Detail;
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

}
