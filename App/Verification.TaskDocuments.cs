using DocumentFormat.OpenXml.Packaging;
using PdfSharp.Drawing;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace DangUy;

internal static partial class Verification
{
    private static void VerifyTaskDocuments(string output)
    {
        var expected = new TaskDocument("Triển khai kế hoạch kiểm tra", "125-CV/ĐU", new DateOnly(2026, 12, 15));
        var dateLine = "Hòa Hội, ngày 15 tháng 12 năm 2026";
        string[] lines = ["ĐẢNG ỦY XÃ HÒA HỘI", "Số: 125-CV/ĐU", dateLine,
            "V/v triển khai kế hoạch kiểm tra", "Kính gửi: Các đơn vị", "Thời gian: ngày 23 tháng 12 năm 2026"];
        Require(TaskDocument.Parse(string.Join('\n', lines)) == expected, "read the letterhead, not the meeting date");
        Require(TaskDocument.Parse("Số: 125-CV/ĐU  " + dateLine + "\nKẾ HOẠCH\nTriển khai kế hoạch\nkiểm tra\n-----\nBan tổ chức xây dựng chương trình.") == expected,
            "separate side-by-side issue details and stop at the heading divider");
        Require(TaskDocument.Parse("Số:\n125-CV/ĐU\nNgày ban hành:\n15/12/2026\nTrích yếu:\nTriển khai kế hoạch kiểm tra\nHạn hoàn thành: 17/12/2026") == expected,
            "table cells with labels on separate lines do not absorb the deadline");
        var missing = TaskDocument.Parse("V/v báo cáo kết quả\nKính gửi: Phòng A\nThực hiện Công văn số 45/VP ngày 14/11/2025");
        Require(missing == new TaskDocument("Báo cáo kết quả", "", null), "do not infer issue details from citations");
        Require(TaskDocument.Parse("Số: 49/QĐ-UBND    Hòa Hội, ngày 31 tháng 02 năm 2026\nQUYẾT ĐỊNH\nVề việc phân công\nnhiệm vụ\nCăn cứ Điều 1") ==
            new TaskDocument("Phân công nhiệm vụ", "49/QĐ-UBND", null), "reject impossible dates and join multiline headings");
        Require(TaskDocument.Parse("Số văn bản: 12/2026/QĐ-UBND\nNgày ban hành: 15/12/2026\nNội dung công việc: Kiểm tra\nThời gian: 20/12/2026") ==
            new TaskDocument("Kiểm tra", "12/2026/QĐ-UBND", expected.Issued), "explicit labels and numeric issue date");

        var docx = Path.Combine(output, "Cong-van-125.docx");
        using (var doc = WordprocessingDocument.Create(docx, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            var header = main.AddNewPart<HeaderPart>();
            static W.Paragraph Paragraph(string text) => new(new W.Run(new W.Text(text)));
            header.Header = new W.Header(new W.Table(new W.TableRow(new W.TableCell(Paragraph(lines[1])),
                new W.TableCell(Paragraph(dateLine)))));
            main.Document = new W.Document(new W.Body(new W.Paragraph(new W.Run(new W.Text("V/v triển khai ")),
                new W.Run(new W.Text("kế hoạch kiểm tra"))), Paragraph(lines[4]), Paragraph(lines[5]),
                new W.SectionProperties(new W.HeaderReference { Id = main.GetIdOfPart(header), Type = W.HeaderFooterValues.Default })));
        }
        Require(TaskDocument.Read(docx) == expected, "read Word header tables and split text runs");
        foreach (var scan in new[] { false, true })
        {
            var path = Path.Combine(output, scan ? "test-scan.pdf" : "test-text.pdf");
            WriteTestLetterPdf(path, lines, scan);
            var result = TaskDocument.Read(path);
            Require(result == expected with { UsedOcr = scan }, $"read PDF (scan={scan}): {result}");
        }

        var store = new WorkStore(Path.Combine(output, $"documents-{Guid.NewGuid():N}.db"));
        store.Initialize();
        var editor = new WorkEditor(null, "Văn phòng", "Chưa phân loại", [], [], [], new SelectionCatalog(store));
        editor.Show();
        editor.DueBox.Text = "26/12/2026";
        editor.DescriptionBox.Text = "Giữ nguyên";
        void Read(string path)
        {
            var frame = new DispatcherFrame();
            var reading = editor.ReadDocumentAsync(path);
            reading.ContinueWith(_ => frame.Continue = false, TaskScheduler.FromCurrentSynchronizationContext());
            Dispatcher.PushFrame(frame);
            reading.GetAwaiter().GetResult();
        }
        Read(docx);
        Require(editor.TitleBox.Text == expected.Title && editor.CodeBox.Text == expected.Code && editor.IssuedBox.Text == "15/12/2026" &&
            editor.DueBox.Text == "26/12/2026" && editor.DescriptionBox.Text == "Giữ nguyên" && store.Load().Count == 0 &&
            editor.SaveButton.IsEnabled, "only three fields change and the editor waits for manual save");
        editor.DueBox.Clear();
        editor.DescriptionBox.Clear();
        CaptureWindow(editor, Path.Combine(output, "task-document.png"));
        var invalid = Path.Combine(output, "invalid.pdf");
        File.WriteAllText(invalid, "invalid");
        Read(invalid);
        Require(editor.ValidationText.Text.Length > 0 && editor.TitleBox.Text == expected.Title &&
            editor.IssuedBox.Text == "15/12/2026" && editor.ReadDocumentButton.IsEnabled, "errors preserve the draft");
        editor.Close();

        using (var partial = WordprocessingDocument.Open(docx, true))
        {
            var main = partial.MainDocumentPart!;
            main.DeleteParts(main.HeaderParts.ToArray());
            main.Document = new W.Document(new W.Body(new W.Paragraph(new W.Run(new W.Text("V/v tổng hợp báo cáo")))));
        }
        editor = new WorkEditor(null, "Văn phòng", "Chưa phân loại", [], [], [], new SelectionCatalog(store));
        editor.Show();
        Read(docx);
        Require(editor.TitleBox.Text == "Tổng hợp báo cáo" && editor.IssuedBox.Text.Length == 0 && editor.CodeBox.Text.Length == 0 &&
            editor.SourceText.Text.Contains("ngày ban hành"), "no silent default date for a partial import");
        editor.Close();
    }

    private static void WriteTestLetterPdf(string path, string[] lines, bool scan)
    {
        using var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using (var graphics = XGraphics.FromPdfPage(page))
        {
            if (!scan)
            {
                var font = new XFont("Times New Roman", 15);
                for (var i = 0; i < lines.Length; i++)
                    graphics.DrawString(lines[i], font, XBrushes.Black, 42, 70 + i * 26);
            }
            else
            {
                // A raster-only page, with no hidden text for the PDF reader.
                var visual = new DrawingVisual();
                using (var context = visual.RenderOpen())
                {
                    context.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1800, 2400));
                    for (var i = 0; i < lines.Length; i++)
                        context.DrawText(new FormattedText(lines[i], CultureInfo.GetCultureInfo("vi-VN"), FlowDirection.LeftToRight,
                            new Typeface("Times New Roman"), 52, Brushes.Black, 1), new Point(140, 140 + 85 * i));
                }
                var bitmap = new RenderTargetBitmap(1800, 2400, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                using var stream = new MemoryStream();
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                png.Save(stream);
                stream.Position = 0;
                using var image = XImage.FromStream(stream);
                graphics.DrawImage(image, 0, 0, 590, 787);
            }
        }
        document.Save(path);
    }
}
