using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace DangUy;

internal static class WorkbookData
{
    private static readonly string[] DateFormats = { "d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "d/M/yy", "d-M-yy", "d.M.yy", "yyyy-MM-dd" };

    public static IReadOnlyList<WorkItem> Read(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(file);
        var rows = new List<WorkItem>();
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (sheetName, scope) in new[] { ("DANH_SACH_CONG_VIEC", WorkScope.Unit), ("DSCV VPĐU", WorkScope.Office) })
        {
            if (!workbook.Worksheets.TryGetWorksheet(sheetName, out var sheet)) continue;
            var header = sheet.Row(3);
            if (!Text(header.Cell(4)).StartsWith("Nội dung công việc", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Không nhận diện được tiêu đề ở dòng 3 của sheet {sheetName}.");

            foreach (var row in sheet.RowsUsed().Where(row => row.RowNumber() > 3))
            {
                var title = Text(row.Cell(4));
                if (title.Length == 0) continue;
                var due = Date(row.Cell(7));
                var done = Date(row.Cell(8));
                var state = Text(row.Cell(9)) switch { "Tạm hoãn" => WorkState.Paused, "Hủy" or "Đã hủy" => WorkState.Cancelled, _ => WorkState.Active };

                var item = new WorkItem
                {
                    Scope = scope,
                    Code = Text(row.Cell(2)), Title = title, Issued = Date(row.Cell(3)), Category = Text(row.Cell(5)),
                    Owners = string.Join(" + ", WorkItem.SplitOwners(Text(row.Cell(6))).Distinct(StringComparer.OrdinalIgnoreCase)),
                    Due = due, DueNote = due.HasValue ? "" : Text(row.Cell(7)),
                    Completed = done, CompletionNote = done.HasValue ? "" : Text(row.Cell(8)), State = state,
                    Result = Text(row.Cell(11)), Description = Text(row.Cell(12)),
                    SourceSheet = sheetName, SourceRow = row.RowNumber()
                };
                var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(item with { Id = "", SourceRow = 0 }, WorkStore.ModelJson)));
                var occurrence = occurrences.TryGetValue(signature, out var count) ? count + 1 : 1;
                occurrences[signature] = occurrence;
                rows.Add(item with { SourceKey = $"{signature}:{occurrence}" });
            }
        }

        if (rows.Count == 0) throw new InvalidDataException("Không tìm thấy nhiệm vụ trong hai sheet theo mẫu gốc.");
        return rows;
    }

    public static void Export(string path, IEnumerable<WorkItem> items, DateOnly today)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Danh sách nhiệm vụ");
        string[] headers = { "Phạm vi", "Số, ký hiệu", "Ngày ban hành", "Nội dung công việc", "Nhóm công việc", "Phụ trách", "Hạn hoàn thành", "Ghi chú thời hạn", "Ngày hoàn thành", "Trạng thái", "Kết quả", "Yêu cầu / ghi chú", "Nguồn", "Nhiệm vụ từ" };
        for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
        var row = 2;
        foreach (var item in items)
        {
            var values = new[] { item.ScopeDisplay, item.Code, "", item.Title, item.Category, item.Owners, "", item.DueNote, "", item.ProgressLabel(today), item.Result, item.Description, item.SourceLabel, item.OriginLabel };
            for (var i = 0; i < values.Length; i++) sheet.Cell(row, i + 1).Value = values[i];
            SetDate(sheet.Cell(row, 3), item.Issued);
            SetDate(sheet.Cell(row, 7), item.Due);
            if (item.Completed.HasValue) SetDate(sheet.Cell(row, 9), item.Completed);
            else sheet.Cell(row, 9).Value = item.CompletionNote;
            row++;
        }
        sheet.SheetView.FreezeRows(1);
        sheet.Range(1, 1, row - 1, headers.Length).SetAutoFilter();
        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#153644");
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        sheet.Columns().Width = 21;
        sheet.Column(4).Width = 72;
        sheet.Columns(11, 12).Width = 36;
        workbook.SaveAs(path);
    }

    internal static string Text(IXLCell cell) => cell.HasFormula || cell.IsEmpty() ? "" : cell.GetString().Trim();

    internal static DateOnly? Date(IXLCell cell)
    {
        if (cell.HasFormula || cell.IsEmpty()) return null;
        if (cell.DataType == XLDataType.DateTime) return DateOnly.FromDateTime(cell.GetDateTime());
        return ParseDate(Text(cell));
    }

    internal static DateOnly? ParseDate(string text) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    internal static void SetDate(IXLCell cell, DateOnly? day)
    {
        if (day is not { } date) return;
        cell.Value = date.ToDateTime(TimeOnly.MinValue);
        cell.Style.DateFormat.Format = "dd/mm/yyyy";
    }
}
