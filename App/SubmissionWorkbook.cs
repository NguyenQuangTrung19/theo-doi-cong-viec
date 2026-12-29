using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using static DangUy.WorkbookData;

namespace DangUy;

internal static class SubmissionWorkbook
{
    private static readonly string[] Headers = ["STT", "Số văn bản", "Ngày tháng năm ban hành văn bản", "Nội dung trình", "Cơ quan trình",
        "Họp Thường trực", "Họp Ban Thường vụ", "Họp Ban Chấp hành", "Trạng thái"];

    private static string Normalize(string text) =>
        string.Join(' ', WorkItem.SearchKey(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool IsHeader(IXLRow row)
    {
        if (Normalize(Text(row.Cell(1))) != "stt" || Normalize(Text(row.Cell(6))) != "ket qua") return false;
        for (var i = 0; i < Headers.Length; i++)
        {
            var header = i is >= 5 and <= 7 ? row.RowBelow() : row;
            var label = Normalize(Text(header.Cell(i + 1)));
            if (i == 2 && label == "ngay ban hanh") continue;
            if (label != Normalize(Headers[i])) return false;
        }
        return true;
    }

    internal static string Signature(Submission item) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(item with { Id = "", SourceKey = "" }, WorkStore.ModelJson)));

    private static string Outcome(IXLCell cell) =>
        !cell.HasFormula && cell.DataType == XLDataType.DateTime ? WorkItem.Format(Date(cell)) : Text(cell);

    internal static Submission[] Read(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(file);
        var header = workbook.Worksheets.SelectMany(sheet => sheet.RowsUsed().Take(30)).FirstOrDefault(IsHeader)
            ?? throw new InvalidDataException("Không tìm thấy tiêu đề nội dung trình ở cột A–I. Dùng Xuất Excel để lấy mẫu.");
        var rows = new List<Submission>();
        foreach (var row in header.Worksheet.RowsUsed().Where(row => row.RowNumber() > header.RowNumber() + 1))
        {
            var content = Text(row.Cell(4));
            if (content.Length == 0) continue;
            var issued = Date(row.Cell(3));
            if (issued is null && Text(row.Cell(3)).Length > 0)
                throw new InvalidDataException($"Ngày ban hành ở dòng {row.RowNumber()} không hợp lệ. Hãy dùng dạng dd/mm/yyyy.");
            var item = new Submission
            {
                Number = Text(row.Cell(1)), Code = Text(row.Cell(2)), Issued = issued, Content = content,
                Agency = Text(row.Cell(5)), StandingResult = Outcome(row.Cell(6)), StandingCommitteeResult = Outcome(row.Cell(7)),
                ExecutiveCommitteeResult = Outcome(row.Cell(8)), Status = Text(row.Cell(9))
            };
            rows.Add(item with { SourceKey = Signature(item) });
        }
        if (rows.Count == 0) throw new InvalidDataException("Không có nội dung trình trong cột D dưới tiêu đề.");
        return rows.ToArray();
    }

    internal static void Export(string path, IEnumerable<Submission> items)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Nội dung trình");
        int[] widths = [8, 19, 20, 46, 26, 24, 24, 24, 20];
        for (var i = 0; i < Headers.Length; i++)
        {
            var column = i + 1;
            sheet.Column(column).Width = widths[i];
            if (i is >= 5 and <= 7) sheet.Cell(2, column).Value = Headers[i];
            else sheet.Range(1, column, 2, column).Merge().FirstCell().Value = Headers[i];
        }
        sheet.Range("F1:H1").Merge().FirstCell().Value = "Kết quả";
        var header = sheet.Range("A1:I2");
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#153644");
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Rows(1, 2).Height = 32;
        sheet.SheetView.FreezeRows(2);
        var row = 3;
        foreach (var item in items)
        {
            string[] values = [item.Number, item.Code, "", item.Content, item.Agency, item.StandingResult,
                item.StandingCommitteeResult, item.ExecutiveCommitteeResult, item.Status];
            for (var i = 0; i < values.Length; i++) sheet.Cell(row, i + 1).Value = values[i];
            SetDate(sheet.Cell(row, 3), item.Issued);
            sheet.Row(row++).Height = 60;
        }
        var table = sheet.Range(1, 1, row - 1, Headers.Length);
        table.Style.Alignment.WrapText = true;
        table.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        table.Style.Border.InsideBorder = table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        sheet.PageSetup.SetRowsToRepeatAtTop(1, 2);
        workbook.SaveAs(path);
    }
}
