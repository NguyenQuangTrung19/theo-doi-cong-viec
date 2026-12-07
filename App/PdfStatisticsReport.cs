using System.IO;
using MigraDoc.DocumentObjectModel;
using static DangUy.StatisticsReportExport;

namespace DangUy;

internal static class PdfStatisticsReport
{
    public static void Write(Stream stream, StatisticsReport report)
    {
        var document = new Document();
        document.Info.Title = report.Title;

        var normal = document.Styles[StyleNames.Normal]!.ParagraphFormat;
        normal.Font.Name = FontName;
        normal.Font.Size = 12;
        normal.Font.Color = Color.Parse("#" + Ink);
        normal.SpaceAfter = 5;

        var section = document.AddSection();
        section.PageSetup.PageWidth = PageWidth;
        section.PageSetup.PageHeight = PageHeight;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = SideMargin;
        section.PageSetup.TopMargin = TopMargin;
        section.PageSetup.BottomMargin = BottomMargin;
        section.PageSetup.HeaderDistance = section.PageSetup.FooterDistance = HeaderDistance;

        var header = section.Headers.Primary.AddParagraph(Header);
        SetFormat(header, 10, Teal, bold: true);
        header.Format.Borders.Bottom.Color = Color.Parse("#" + Line);
        header.Format.Borders.Bottom.Width = 0.7;
        header.Format.Borders.DistanceFromBottom = 5;

        var footer = section.Footers.Primary.AddParagraph("Trang ");
        SetFormat(footer, 10, Muted);
        footer.Format.Alignment = ParagraphAlignment.Center;
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();

        SetFormat(section.AddParagraph(report.Title), 22, Ink, bold: true);
        SetFormat(section.AddParagraph(report.ReportDate), 11, Muted);
        SetFormat(AddParagraph(section, report.Scope), 11, Muted);
        AddHeading(section, "Tổng hợp");
        AddMetrics(section, report.Metrics);
        var summary = AddParagraph(section, report.SummaryNote);
        SetFormat(summary, 11, Muted);
        summary.Format.SpaceBefore = 7;

        AddHeading(section, report.ListTitle);
        if (report.Entries.Length == 0) AddParagraph(section, report.EmptyText);
        for (var index = 0; index < report.Entries.Length; index++)
        {
            var entry = report.Entries[index];
            var keepTogether = entry.IsCompact;
            var title = AddParagraph(section, $"{index + 1}. {entry.Title}");
            SetFormat(title, 12, Ink, bold: true);
            title.Format.SpaceBefore = 9;
            title.Format.SpaceAfter = 3;
            title.Format.KeepWithNext = true;
            title.Format.Borders.Top.Color = Color.Parse("#" + Line);
            title.Format.Borders.Top.Width = 0.5;
            title.Format.Borders.DistanceFromTop = 6;

            var status = AddParagraph(section, entry.Status);
            SetFormat(status, 11, Teal, bold: true);
            status.Format.KeepWithNext = keepTogether && entry.Details.Length > 0;
            status.Format.KeepTogether = keepTogether;
            for (var detailIndex = 0; detailIndex < entry.Details.Length; detailIndex++)
            {
                var detail = AddParagraph(section, entry.Details[detailIndex]);
                detail.Format.KeepWithNext = keepTogether && detailIndex < entry.Details.Length - 1;
                detail.Format.KeepTogether = keepTogether;
            }
        }

        var renderer = new MigraDoc.Rendering.PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var pdf = renderer.PdfDocument;
        pdf.Save(stream, closeStream: false);
    }

    private static void AddHeading(Section section, string text)
    {
        var paragraph = section.AddParagraph(text);
        SetFormat(paragraph, 15, Teal, bold: true);
        paragraph.Format.SpaceBefore = 12;
        paragraph.Format.KeepWithNext = true;
    }

    private static void AddMetrics(Section section, ReportMetric[] metrics)
    {
        var table = section.AddTable();
        table.Rows.LeftIndent = Unit.Zero;
        table.TopPadding = table.BottomPadding = Unit.FromPoint(4);
        table.Borders.Color = Color.Parse("#" + White);
        table.Borders.Width = 1;
        foreach (var _ in metrics)
            table.AddColumn(ContentWidth / metrics.Length);

        var labels = table.AddRow();
        labels.KeepWith = 1;
        var counts = table.AddRow();
        for (var index = 0; index < metrics.Length; index++)
        {
            var background = Color.Parse("#" + (index == 0 ? Teal : Tint));
            var foreground = index == 0 ? White : Teal;
            labels.Cells[index].Shading.Color = counts.Cells[index].Shading.Color = background;
            var label = labels.Cells[index].AddParagraph(metrics[index].Label);
            var count = counts.Cells[index].AddParagraph(metrics[index].Count.ToString());
            SetFormat(label, 10, foreground, bold: true);
            SetFormat(count, 18, foreground, bold: true);
            label.Format.Alignment = count.Format.Alignment = ParagraphAlignment.Center;
            label.Format.SpaceAfter = count.Format.SpaceAfter = 0;
        }
    }

    private static Paragraph AddParagraph(Section section, string text)
    {
        var paragraph = section.AddParagraph();
        var lines = TextLines(text);
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0) paragraph.AddLineBreak();
            if (lines[index].Length > 0) paragraph.AddText(lines[index]);
        }
        return paragraph;
    }

    private static void SetFormat(Paragraph paragraph, int size, string color, bool bold = false)
    {
        paragraph.Format.Font.Name = FontName;
        paragraph.Format.Font.Size = size;
        paragraph.Format.Font.Color = Color.Parse("#" + color);
        paragraph.Format.Font.Bold = bold;
    }
}
