using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using static DangUy.StatisticsReportExport;

namespace DangUy;

internal static class WordStatisticsReport
{
    public static void Write(Stream stream, StatisticsReport report)
    {
        using var file = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document);
        file.PackageProperties.Title = report.Title;
        var main = file.AddMainDocumentPart();
        main.AddNewPart<StyleDefinitionsPart>().Styles = CreateStyles();

        var header = main.AddNewPart<HeaderPart>();
        header.Header = new Header(ParagraphWithText(StatisticsReportExport.Header, "ReportHeader"));
        var footer = main.AddNewPart<FooterPart>();
        var page = ParagraphWithText("Trang ", "ReportFooter");
        page.Append(new SimpleField(new Run(new Text("1"))) { Instruction = " PAGE " },
            TextRun(" / "), new SimpleField(new Run(new Text("1"))) { Instruction = " NUMPAGES " });
        footer.Footer = new Footer(page);

        var body = new Body(
            ParagraphWithText(report.Title, "Title"),
            ParagraphWithText(report.ReportDate, "ReportMeta"),
            ParagraphWithText(report.Scope, "ReportMeta"),
            ParagraphWithText("Tổng hợp", "Heading1"),
            MetricsTable(report.Metrics),
            ParagraphWithText(report.SummaryNote, "ReportSummary"),
            ParagraphWithText(report.ListTitle, "Heading1"));
        if (report.Entries.Length == 0) body.Append(ParagraphWithText(report.EmptyText));
        for (var index = 0; index < report.Entries.Length; index++)
        {
            var entry = report.Entries[index];
            var keepTogether = entry.IsCompact;
            body.Append(ParagraphWithText($"{index + 1}. {entry.Title}", "ReportEntry"),
                ParagraphWithText(entry.Status, "ReportStatus", keepTogether && entry.Details.Length > 0, keepTogether));
            for (var detailIndex = 0; detailIndex < entry.Details.Length; detailIndex++)
                body.Append(ParagraphWithText(entry.Details[detailIndex], keepNext: keepTogether && detailIndex < entry.Details.Length - 1,
                    keepLines: keepTogether));
        }

        body.Append(new SectionProperties(
            new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(header) },
            new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) },
            new PageSize { Width = Twips(PageWidth), Height = Twips(PageHeight) },
            new PageMargin { Top = (int)Twips(StatisticsReportExport.TopMargin), Bottom = (int)Twips(StatisticsReportExport.BottomMargin),
                Left = Twips(SideMargin), Right = Twips(SideMargin), Header = Twips(HeaderDistance), Footer = Twips(HeaderDistance) }));
        main.Document = new Document(body);
    }

    private static Styles CreateStyles()
    {
        var styles = new Styles(
            StyleFor("Normal", "Normal", 12, Ink),
            StyleFor("Title", "Title", 22, Ink, bold: true),
            StyleFor("Heading1", "heading 1", 15, Teal, bold: true, before: 12, keepNext: true),
            StyleFor("ReportMeta", "Phạm vi báo cáo", 11, Muted),
            StyleFor("ReportSummary", "Ghi chú thống kê", 11, Muted, before: 7),
            StyleFor("ReportEntry", "Mục báo cáo", 12, Ink, bold: true, before: 9, after: 3, keepNext: true),
            StyleFor("ReportStatus", "Trạng thái", 11, Teal, bold: true),
            StyleFor("ReportHeader", "Đầu trang báo cáo", 10, Teal, bold: true),
            StyleFor("ReportFooter", "Số trang báo cáo", 10, Muted, center: true),
            StyleFor("MetricLabel", "Chỉ số thống kê", 10, Teal, bold: true, center: true, after: 0, keepNext: true),
            StyleFor("MetricCount", "Số liệu thống kê", 18, Teal, bold: true, center: true, after: 0));
        var header = styles.Elements<Style>().Single(style => style.StyleId?.Value == "ReportHeader");
        header.StyleParagraphProperties!.PrependChild(new ParagraphBorders(
            new BottomBorder { Val = BorderValues.Single, Size = 6, Color = Line, Space = 5 }));
        var entry = styles.Elements<Style>().Single(style => style.StyleId?.Value == "ReportEntry");
        entry.StyleParagraphProperties!.InsertAfter(new ParagraphBorders(
            new TopBorder { Val = BorderValues.Single, Size = 4, Color = Line, Space = 6 }),
            entry.StyleParagraphProperties.GetFirstChild<KeepNext>());
        return styles;
    }

    private static Style StyleFor(string id, string name, int size, string color, bool bold = false,
        int before = 0, int after = 5, bool keepNext = false, bool center = false)
    {
        var style = new Style { Type = StyleValues.Paragraph, StyleId = id, Default = id == "Normal" };
        style.Append(new StyleName { Val = name });
        if (id != "Normal") style.Append(new BasedOn { Val = "Normal" });
        var properties = new StyleParagraphProperties();
        if (keepNext) properties.Append(new KeepNext());
        properties.Append(new SpacingBetweenLines { Before = TwipText(before), After = TwipText(after), Line = "264", LineRule = LineSpacingRuleValues.Auto });
        if (center) properties.Append(new Justification { Val = JustificationValues.Center });
        if (id == "Heading1") properties.Append(new OutlineLevel { Val = 0 });
        style.Append(properties);
        var run = new StyleRunProperties(new RunFonts { Ascii = FontName, HighAnsi = FontName, EastAsia = FontName, ComplexScript = FontName });
        if (bold) run.Append(new Bold());
        run.Append(new Color { Val = color }, new FontSize { Val = (2 * size).ToString(CultureInfo.InvariantCulture) },
            new Languages { Val = "vi-VN" });
        style.Append(run);
        return style;
    }

    private static Table MetricsTable(ReportMetric[] metrics)
    {
        var table = new Table(new TableProperties(
            new TableWidth { Type = TableWidthUnitValues.Dxa, Width = TwipText(ContentWidth) },
            new TableBorders(new InsideHorizontalBorder { Val = BorderValues.Single, Size = 8, Color = White },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 8, Color = White }),
            new TableLayout { Type = TableLayoutValues.Fixed },
            new TableCellMarginDefault(
                new TopMargin { Type = TableWidthUnitValues.Dxa, Width = "80" },
                new TableCellLeftMargin { Type = TableWidthValues.Dxa, Width = 80 },
                new BottomMargin { Type = TableWidthUnitValues.Dxa, Width = "80" },
                new TableCellRightMargin { Type = TableWidthValues.Dxa, Width = 80 })));
        var columnWidth = TwipText(ContentWidth / metrics.Length);
        table.Append(new TableGrid(metrics.Select(_ => new GridColumn { Width = columnWidth })));
        var labels = new TableRow(new TableRowProperties(new CantSplit(), new TableHeader()));
        var counts = new TableRow(new TableRowProperties(new CantSplit()));
        for (var index = 0; index < metrics.Length; index++)
        {
            labels.Append(MetricCell(metrics[index].Label, "MetricLabel", columnWidth, index == 0));
            counts.Append(MetricCell(metrics[index].Count.ToString(), "MetricCount", columnWidth, index == 0));
        }
        table.Append(labels, counts);
        return table;
    }

    private static TableCell MetricCell(string text, string style, string width, bool first)
    {
        var paragraph = ParagraphWithText(text, style);
        if (first) paragraph.GetFirstChild<Run>()!.RunProperties = new RunProperties(new Color { Val = White });
        return new TableCell(new TableCellProperties(
            new TableCellWidth { Type = TableWidthUnitValues.Dxa, Width = width },
            new Shading { Val = ShadingPatternValues.Clear, Fill = first ? Teal : Tint }), paragraph);
    }

    private static Paragraph ParagraphWithText(string text, string style = "Normal", bool keepNext = false, bool keepLines = false)
    {
        var properties = new ParagraphProperties(new ParagraphStyleId { Val = style });
        if (keepNext) properties.Append(new KeepNext());
        if (keepLines) properties.Append(new KeepLines());
        var paragraph = new Paragraph(properties);
        var lines = TextLines(text);
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0) paragraph.Append(new Run(new Break()));
            paragraph.Append(TextRun(lines[index]));
        }
        return paragraph;
    }

    private static Run TextRun(string value) => new(new Text(value) { Space = SpaceProcessingModeValues.Preserve });
    private static uint Twips(double points) => (uint)Math.Round(20 * points);
    private static string TwipText(double points) => Twips(points).ToString(CultureInfo.InvariantCulture);
}
