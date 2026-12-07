using System;
using System.IO;
using System.Linq;
using System.Text;

namespace DangUy;

internal sealed record ReportMetric(string Label, int Count);
internal sealed record ReportEntry(string Title, string Status, string[] Details)
{
    // Keep short entries on one page while allowing long narratives to flow.
    public bool IsCompact => Title.Length + Status.Length + Details.Sum(line => line.Length) <= 720 &&
        Details.Length <= 5 && !Title.Contains('\n') && Details.All(line => !line.Contains('\n'));
}

internal sealed record StatisticsReport(string Title, string ListTitle, string FileName, string ItemLabel,
    DateOnly Date, string Selection, ReportMetric[] Metrics, string SummaryNote, ReportEntry[] Entries)
{
    public string ReportDate => $"Lập ngày {WorkItem.Format(Date)}";
    public string Scope => $"Dữ liệu báo cáo: {Selection}";
    public string EmptyText => $"Không có {ItemLabel} phù hợp với kỳ báo cáo hoặc bộ lọc đã chọn.";
}

internal static class StatisticsReportExport
{
    internal const string Header = "THEO DÕI CÔNG VIỆC";
    internal const string FontName = "Times New Roman";
    internal const string Ink = "18343D";
    internal const string Muted = "48646D";
    internal const string Teal = "206069";
    internal const string Tint = "ECF5F5";
    internal const string Line = "D0E3E7";
    internal const string White = "FFFFFF";
    internal const double PageWidth = 595.28;
    internal const double PageHeight = 841.89;
    internal const double SideMargin = 48;
    internal const double TopMargin = 57;
    internal const double BottomMargin = 50;
    internal const double ContentWidth = PageWidth - 2 * SideMargin;
    internal const double HeaderDistance = 25;

    public static void Save(string path, StatisticsReport report, bool isWord)
    {
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".report-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                if (isWord) WordStatisticsReport.Write(stream, report);
                else PdfStatisticsReport.Write(stream, report);
            }
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal static string[] TextLines(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is 9 or 10 or 13 || (rune.Value >= 32 && rune.Value is not (0xFFFE or 0xFFFF)))
                result.Append(rune.ToString());
        }
        return result.ToString().Normalize(NormalizationForm.FormC)
            .Replace("\r\n", "\n").Replace('\r', '\n').Replace('\t', ' ').Split('\n');
    }
}
