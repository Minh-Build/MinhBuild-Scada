using ClosedXML.Excel;
using Scada.Core.Alarms;
using Scada.Core.Devices;

namespace Scada.Data;

/// <summary>
/// File Excel danh sách Alarm của một trạm. Không có cột địa chỉ PLC: địa chỉ tính từ dải Alarm ở Cài đặt → Truyền thông.
/// Dòng 1: Trạm | mã trạm | tên. Dòng 3: tiêu đề. Từ dòng 4: mỗi dòng một alarm.
/// </summary>
public static class AlarmListExcel
{
    public const string SheetName = "Alarm";
    private const int HeaderRow = 3;
    private static readonly string[] Columns = ["Mã", "Bit", "Nội dung", "Mức độ", "Nguyên nhân", "Cách xử lý"];

    /// <summary>Trạm PLC với hướng dẫn hệ thống mặc định.</summary>
    public static void Export(string path, DeviceConfig device) =>
        Export(path, device.Id, device.DisplayName, device.Alarms,
            SystemAlarms.For(SystemAlarmScope.Station).Select(SystemAlarms.DefaultGuide).ToList());

    /// <summary>Alarm hệ thống xuất ở đầu file, cột Bit = SYS.</summary>
    public static void Export(string path, string scopeId, string displayName,
        IReadOnlyList<AlarmDefinition> userAlarms, IReadOnlyList<AlarmDefinition> systemGuides)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SheetName);
        ws.Cell(1, 1).Value = "Trạm";
        ws.Cell(1, 2).Value = scopeId;
        ws.Cell(1, 3).Value = displayName;
        ws.Range(1, 1, 1, 3).Style.Font.Bold = true;

        for (int c = 0; c < Columns.Length; c++) ws.Cell(HeaderRow, c + 1).Value = Columns[c];
        var header = ws.Range(HeaderRow, 1, HeaderRow, Columns.Length);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E78");
        ws.SheetView.FreezeRows(HeaderRow);

        int row = HeaderRow + 1;
        foreach (var a in systemGuides)
        {
            ws.Cell(row, 1).Value = a.Code;
            ws.Cell(row, 2).Value = AlarmImportPlanner.SystemBit;
            ws.Cell(row, 3).Value = a.Text;
            ws.Cell(row, 4).Value = AlarmDefinition.SeverityName(a.Severity);
            ws.Cell(row, 5).Value = string.Join("\n", a.Causes);
            ws.Cell(row, 6).Value = string.Join("\n", a.Steps);
            ws.Range(row, 1, row, 4).Style.Fill.BackgroundColor = XLColor.FromHtml("#EDEDED");
            ws.Range(row, 1, row, 4).Style.Font.FontColor = XLColor.FromHtml("#555555");
            row++;
        }
        foreach (var a in userAlarms.OrderBy(a => a.No))
        {
            ws.Cell(row, 1).Value = a.Code;
            ws.Cell(row, 2).Value = a.No;
            ws.Cell(row, 3).Value = a.Text;
            ws.Cell(row, 4).Value = AlarmDefinition.SeverityName(a.Severity);
            ws.Cell(row, 5).Value = string.Join("\n", a.Causes);
            ws.Cell(row, 6).Value = string.Join("\n", a.Steps);
            row++;
        }

        int last = Math.Max(row + 200, HeaderRow + 300);
        ws.Range(HeaderRow + 1, 4, last, 4).CreateDataValidation().List("\"Heavy,Light\"");
        ws.Range(HeaderRow + 1, 5, last, 6).Style.Alignment.WrapText = true;
        ws.Range(HeaderRow + 1, 1, last, 6).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        ws.Column(1).Width = 12;
        ws.Column(2).Width = 6;
        ws.Column(3).Width = 40;
        ws.Column(4).Width = 9;
        ws.Column(5).Width = 45;
        ws.Column(6).Width = 60;
        wb.SaveAs(path);
    }

    public static AlarmFile Read(string path)
    {
        var errors = new List<string>();
        var rows = new List<AlarmFileRow>();
        using var wb = new XLWorkbook(path);
        if (!wb.Worksheets.TryGetWorksheet(SheetName, out var ws))
        {
            errors.Add($"Không có sheet '{SheetName}'");
            return new AlarmFile("", rows, errors);
        }

        var station = ws.Cell(1, 2).GetString().Trim();
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int lastColumn = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (int c = 1; c <= lastColumn; c++)
        {
            var name = ws.Cell(HeaderRow, c).GetString().Trim();
            if (name.Length > 0) columns[name] = c;
        }
        var missing = Columns.Take(4).Where(c => !columns.ContainsKey(c)).ToList();
        if (missing.Count > 0)
        {
            errors.Add($"Dòng {HeaderRow} thiếu cột: {string.Join(", ", missing)}");
            return new AlarmFile(station, rows, errors);
        }

        string Get(IXLRow r, string column) => columns.TryGetValue(column, out var c) ? r.Cell(c).GetString() : "";
        int lastRow = ws.LastRowUsed()?.RowNumber() ?? HeaderRow;
        for (int rowNo = HeaderRow + 1; rowNo <= lastRow; rowNo++)
        {
            var r = ws.Row(rowNo);
            var values = Columns.Select(c => Get(r, c)).ToArray();
            if (values.All(v => v.Trim().Length == 0)) continue;
            rows.Add(new AlarmFileRow(rowNo, values[0], values[1], values[2], values[3], values[4], values[5]));
        }
        return new AlarmFile(station, rows, errors);
    }
}
