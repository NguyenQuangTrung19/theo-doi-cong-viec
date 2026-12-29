using DocumentFormat.OpenXml.Packaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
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

        Require(TaskDocument.Parse("ĐẢNG ỦY XÃ | S ố : 1 2 5 ‑ CV /\nĐU\nHòa Hội ngày 1 5\ntháng 12 năm 2 0 2 6\n" + lines[3]) == expected,
            "read a broken number and a multiline date without a comma");
        Require(TaskDocument.Parse("Hoa Hoi ngay 15 thang I2 nam 2O26  |  So: 125-CV/ĐU\n" + lines[3]) == expected,
            "recover OCR digits and reversed columns");
        Require(TaskDocument.Parse("Số:    -CV/ĐU\nHòa Hội, ngày   tháng 12 năm 2026\nV/v thực hiện Công văn số 90/VP ngày 01/11/2025\nKính gửi: A") ==
            new TaskDocument("Thực hiện Công văn số 90/VP ngày 01/11/2025", "", null), "do not fill blank fields from the subject");

        Require(TaskDocument.Parse("V/v tổ chức hội nghị\nngày 15 tháng 12 năm 2026\nKính gửi: A") ==
            new TaskDocument("Tổ chức hội nghị ngày 15 tháng 12 năm 2026", "", null), "keep a wrapped meeting date in the title");

        var stamped = Path.Combine(output, "test-stamped.pdf");
        using (var pdf = new PdfSharp.Pdf.PdfDocument())
        {
            var page = pdf.AddPage();
            using (var graphics = XGraphics.FromPdfPage(page))
            {
                var font = new XFont("Times New Roman", 14);
                void Draw(string text, double x, double y) => graphics.DrawString(text, font, XBrushes.Black, x, y);
                Draw("Số", 65, 95);
                Draw("-CV/ĐU", 119, 95);
                Draw("Hòa Hội, ngày", 275, 95);
                Draw("tháng", 384, 95);
                Draw("năm 2026", 446, 95);
                Draw(lines[3], 65, 130);
                Draw(lines[4], 65, 175);
                Draw("12", 425, 93);
            }
            // Signing tools can add the issue number and day as independent
            // signature appearances, leaving empty spaces in the text layer.
            var fontResource = new PdfDictionary(pdf);
            fontResource.Elements.SetName("/Type", "/Font");
            fontResource.Elements.SetName("/Subtype", "/Type1");
            fontResource.Elements.SetName("/BaseFont", "/Helvetica");
            var fonts = new PdfDictionary(pdf);
            fonts.Elements["/F1"] = fontResource;
            var annotations = new PdfArray(pdf);
            void Stamp(string digits, double x)
            {
                var appearance = new PdfDictionary(pdf);
                appearance.Elements.SetName("/Type", "/XObject");
                appearance.Elements.SetName("/Subtype", "/Form");
                appearance.Elements["/BBox"] = new PdfRectangle(new XRect(0, 0, 26, 18));
                var resources = new PdfDictionary(pdf);
                resources.Elements["/Font"] = fonts;
                appearance.Elements["/Resources"] = resources;
                appearance.CreateStream(System.Text.Encoding.ASCII.GetBytes($"BT /F1 14 Tf 0 3 Td ({digits}) Tj ET"));
                pdf.Internals.AddObject(appearance);
                var ap = new PdfDictionary(pdf);
                ap.Elements["/N"] = appearance.Reference!;
                var widget = new PdfDictionary(pdf);
                widget.Elements.SetName("/Subtype", "/Widget");
                widget.Elements.SetName("/FT", "/Sig");
                widget.Elements["/Rect"] = new PdfRectangle(new XRect(x, page.Height.Point - 95, 26, 18));
                widget.Elements["/AP"] = ap;
                pdf.Internals.AddObject(widget);
                annotations.Elements.Add(widget.Reference!);
            }
            Stamp("125", 91);
            Stamp("15", 363);
            page.Elements["/Annots"] = annotations;
            pdf.Save(stamped);
        }
        var stampedFields = TaskDocument.Read(stamped);
        Require(stampedFields == expected, $"reassemble overlaid digits by position: {stampedFields}");

        var docx = Path.Combine(output, "Cong-van-125.docx");
        using (var doc = WordprocessingDocument.Create(docx, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            var header = main.AddNewPart<HeaderPart>();
            static W.Paragraph Paragraph(string text) => new(new W.Run(new W.Text(text)));
            header.Header = new W.Header(new W.Table(new W.TableRow(new W.TableCell(Paragraph("Số, ký hiệu:"), Paragraph("125 – CV/"), Paragraph("ĐU")),
                new W.TableCell(Paragraph("Hòa Hội ngày 15 tháng"), Paragraph("12 năm 2026")))));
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

        var twoColumns = Path.Combine(output, "test-columns.pdf");
        WriteTestLetterPdf(twoColumns, lines, true, true);
        var columns = TaskDocument.Read(twoColumns);
        Require(columns == expected with { UsedOcr = true }, $"scan a two-column letterhead: {columns}");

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

    private static void WriteTestLetterPdf(string path, string[] lines, bool scan, bool twoColumns = false)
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
                    void Draw(string text, int x, int row) =>
                        context.DrawText(new FormattedText(text, CultureInfo.GetCultureInfo("vi-VN"), FlowDirection.LeftToRight,
                            new Typeface("Times New Roman"), 52, Brushes.Black, 1), new Point(x, 140 + 85 * row));
                    if (twoColumns) Draw("ĐẢNG CỘNG SẢN VIỆT NAM", 910, 0);
                    for (var i = 0; i < lines.Length; i++)
                    {
                        if (twoColumns && i == 2) Draw(lines[i], 880, 1);
                        else Draw(lines[i], 140, i);
                    }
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
