using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DangUy;

internal sealed record TaskDocument(string Title, string Code, DateOnly? Issued, bool UsedOcr = false)
{
    public bool Any => Title.Length > 0 || Code.Length > 0 || Issued.HasValue;
    public bool Complete => Title.Length > 0 && Code.Length > 0 && Issued.HasValue;

    internal TaskDocument WithFallback(TaskDocument scan) => this with
    {
        Title = Title.Length == 0 ? scan.Title : Title,
        Code = Code.Length == 0 ? scan.Code : Code,
        Issued = Issued ?? scan.Issued
    };

    internal static TaskDocument Read(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (file.Length > 30 * 1024 * 1024) throw new InvalidDataException("Tệp lớn hơn 30 MB. Hãy tách trang đầu để nhập.");
        var result = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".docx" => ReadWord(file),
            ".pdf" => TaskPdfReader.Read(ReadBytes(file)),
            _ => throw new InvalidDataException("Chọn PDF hoặc Word (.docx). Với tệp .doc, hãy lưu lại thành .docx.")
        };
        if (!result.Any) throw new InvalidDataException("Chưa tìm thấy trích yếu, số hoặc ngày ban hành. Hãy kiểm tra văn bản hoặc nhập tay.");
        return result;
    }

    private static byte[] ReadBytes(Stream file)
    {
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static TaskDocument ReadWord(Stream stream)
    {
        using var doc = WordprocessingDocument.Open(stream, false, new OpenSettings { MaxCharactersInPart = 24 * 1024 * 1024 });
        var main = doc.MainDocumentPart ?? throw new InvalidDataException("Không tìm thấy nội dung Word.");
        var text = new StringBuilder();
        // Include text in header tables and merge runs split by Word formatting.
        var parts = main.HeaderParts.Select(p => p.Header.Descendants<Paragraph>())
            .Append(main.Document.Descendants<Paragraph>());
        foreach (var part in parts)
        foreach (var paragraph in part)
        {
            foreach (var element in paragraph.Descendants())
            {
                if (element is Text t) text.Append(t.Text);
                else if (element is Break or CarriageReturn) text.AppendLine();
                else if (element is TabChar) text.Append(' ');
            }
            text.AppendLine();
            if (text.Length > 16000) return Parse(text.ToString());
        }
        return Parse(text.ToString());
    }

    private static Regex Pattern(string expression) =>
        new(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    // Spaces and line breaks can occur inside a field in a table or a signed PDF.
    // Restrict digit substitutions to numeric parts, preserving the issuing agency.
    private const string Digit = @"[0-9OoIl]";
    private const string Pair = Digit + @"(?: *" + Digit + ")?";
    private static readonly Regex Number = Pattern(
        @"(?<!\p{L})s *[ốôổỗồộóo0](?:\s+v[ăa]n\s+b[ảa]n|\s*,?\s*k[ýy]\s+hi[ệe]u(?:\s+v[ăa]n\s+b[ảa]n)?)?\s*[:：.]?\s*" +
        @"(?<digits>" + Digit + @"(?: *" + Digit + @"){0,6})(?<suffix>(?:\s*[/\-‐‑–—−]\s*[\p{L}\d.]{1,24}){0,6})(?=\s|[,;|)]|$)");
    private static readonly Regex Date = Pattern(
        @"(?<![\p{L}\d/.-])(?<label>ng[àaá]y(?:\s+ban\s+h[àa]nh)?\s*[:：]?\s*)?" +
        @"(?<day>" + Pair + @")\s*(?:th[áaàả]ng|[/.-])\s*(?<month>" + Pair + @")\s*(?:n[ăa]m|[/.-])\s*" +
        @"(?<year>[12](?: *" + Digit + @"){3})\b");
    private static readonly Regex Reference = Pattern(
        @"\b(?:v\s*/\s*v|về việc|căn cứ|theo|thực hiện|công văn|quyết định|kế hoạch|thông báo|nghị quyết|giấy mời|báo cáo|văn bản|họp|hạn|thời gian|ngày ký|(?:vào|đến|trước|từ)\s*$)\b");
    private static readonly Regex Body = Pattern(
        @"^(?:kính\s+(?:gửi|mời)|căn\s+cứ|thực\s+hiện\s+(?:công văn|kế hoạch|chỉ đạo|thông báo|quyết định)\s+số|theo\s+(?:công văn|đề nghị)|thời gian|địa điểm|thành phần|chủ trì|nơi nhận|hạn (?:hoàn thành|xử lý)|người phụ trách|ghi chú\s*[:：]|điều\s+1|[IVX\d]+[.)]\s|[–_*=-]{3,}|quyết định\s*[:：])");
    private static readonly Regex Divider = Pattern(@"^[-–—_*=]{3,}$");
    private static readonly Regex Subject = Pattern(
        @"^(?:(?:trích yếu(?: nội dung)?|nội dung(?: công việc)?|chủ đề)\s*[:：]\s*|(?:v\s*/\s*v\b|về việc\b)\s*[:：]?\s*)");
    private static readonly Regex Kind = Pattern(
        @"^(?:công văn|thông báo|kế hoạch|báo cáo|giấy mời|thư mời|quyết định|nghị quyết|chỉ thị|tờ trình|hướng dẫn|chương trình|kết luận|công điện|đề án|quy định|quy chế|thông tri|giấy triệu tập)\b\s*[:：–-]?\s*");

    internal static TaskDocument Parse(string input)
    {
        // Word tables and PDFs can split labels and values across lines.
        input = Regex.Replace(input, @"(?im)^((?:số(?: văn bản)?|ngày ban hành|trích yếu|nội dung công việc)\s*[:：])\s*\r?\n\s*", "$1 ");
        var lines = input.Normalize().Replace('\ufeff', ' ').Replace('\u200c', ' ').Replace('\u200d', ' ').Replace('\u00ad', '-').Replace('\u200b', ' ')
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => Regex.Replace(line, @"\s+", " ").Trim()).Where(line => line.Length > 0).Take(45).ToArray();
        var heading = new List<string>();
        foreach (var line in lines.Take(25))
        {
            if (Divider.IsMatch(line))
            {
                if (heading.Any(s => Subject.IsMatch(s) || Kind.IsMatch(s))) heading.Add(line);
                continue;
            }
            if (Body.IsMatch(line)) break;
            heading.Add(line);
        }

        var header = string.Join('\n', heading);
        var (code, issued) = ExtractIssueDetails(ref header);
        var title = FindSubject(header.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(), lines);
        return new(title, code, issued);
    }

    private static string Digits(string text) => text.Replace(" ", "").Replace('O', '0').Replace('o', '0')
        .Replace('I', '1').Replace('i', '1').Replace('l', '1').Replace('L', '1');

    private static string LinePrefix(string header, int index) =>
        index == 0 ? "" : header[(header.LastIndexOf('\n', index - 1) + 1)..index];

    private static (string, DateOnly?) ExtractIssueDetails(ref string header)
    {
        string code = "";
        DateOnly? issued = null;
        foreach (Match number in Number.Matches(header))
        {
            var prefix = LinePrefix(header, number.Index).Trim(' ', '|', '*');
            var digits = number.Groups["digits"].Value;
            if (!digits.Any(char.IsAsciiDigit) || Subject.IsMatch(prefix) || Reference.IsMatch(prefix)) continue;
            var suffix = Regex.Replace(number.Groups["suffix"].Value, @"\s+", "").TrimEnd('.');
            if (prefix.Length > 0 && suffix.Length == 0 && !number.Value.Contains(':') && !number.Value.Contains('：')) continue;
            code = Digits(digits) + Regex.Replace(suffix, "[‐‑–—−]", "-");
            header = header.Remove(number.Index, number.Length);
            break;
        }

        foreach (Match date in Date.Matches(header))
        {
            var prefix = LinePrefix(header, date.Index);
            var place = prefix.Trim(' ', '|', '*', ',', '.', '-', '–');
            // A date from the subject, a citation or a deadline is not the issue date.
            if (place.Length == 0 && !date.Groups["label"].Value.Contains("ban", StringComparison.OrdinalIgnoreCase) &&
                header[..date.Index].Split('\n').Any(line => Subject.IsMatch(line.Trim()))) continue;
            if (place.Length > 80 || Subject.IsMatch(place) || Reference.IsMatch(place) ||
                (place.Length > 0 && !date.Groups["label"].Success && !prefix.TrimEnd().EndsWith(',') &&
                 !place.Equals("ban hành", StringComparison.OrdinalIgnoreCase))) continue;
            string Part(string name) => Digits(date.Groups[name].Value);
            var year = Part("year");
            if (year[0..2] is not ("19" or "20")) continue;
            issued = WorkbookData.ParseDate($"{Part("day")}/{Part("month")}/{year}");
            header = header.Remove(date.Index - prefix.Length, prefix.Length + date.Length);
            break;
        }
        return (code, issued);
    }

    private static string FindSubject(List<string> heading, string[] lines)
    {
        var start = heading.FindIndex(s => Subject.IsMatch(s));
        if (start < 0) start = heading.FindIndex(s => Kind.IsMatch(s));
        if (start < 0) start = heading.FindIndex(s => s.StartsWith("Về ", StringComparison.OrdinalIgnoreCase));
        if (start >= 0)
        {
            var first = heading[start];
            var prefix = Subject.Match(first);
            if (!prefix.Success) prefix = Kind.Match(first);
            var parts = new List<string> { first[prefix.Length..].Trim() };
            foreach (var line in heading.Skip(start + 1).Take(5))
            {
                if (Divider.IsMatch(line) && !parts.Any(p => p.Length > 0)) continue;
                if (parts[^1].EndsWith('.') || parts[^1].EndsWith(';') || Divider.IsMatch(line) || Body.IsMatch(line) || line.EndsWith(':') || line.StartsWith("ĐẢNG CỘNG SẢN", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("CỘNG HÒA", StringComparison.OrdinalIgnoreCase) || Number.IsMatch(line) ||
                    line.Contains("đề nghị", StringComparison.OrdinalIgnoreCase) && parts.Any(p => p.Length > 0)) break;
                if (line.StartsWith("Độc lập", StringComparison.OrdinalIgnoreCase)) continue;
                parts.Add(line);
            }
            var subject = string.Join(' ', parts).Trim();
            if (subject.Length > 0) return CleanTitle(subject);
        }

        // Invitations sometimes put the actual subject only after the addressee.
        var body = string.Join(' ', lines);
        var explicitTitle = Pattern(@"(?:nội dung(?: công việc| cuộc họp)?|trích yếu|chủ đề)\s*[:：]\s*(.+?)(?=\s*(?:[-–•]|\d+\.)?\s*(?:thời gian|địa điểm|thành phần|chủ trì|hạn hoàn thành)\s*[:：]|$)").Match(body);
        if (explicitTitle.Success) return CleanTitle(explicitTitle.Groups[1].Value);
        var invite = Pattern(@"kính mời.{0,180}?\s(?:tham )?dự\s+(.+?)(?=[.;]|\s+(?:vào lúc|thời gian|địa điểm)\b|$)").Match(body);
        return invite.Success ? CleanTitle(invite.Groups[1].Value) : "";
    }

    private static string CleanTitle(string text)
    {
        var subject = Regex.Split(text, @"\s+(?:kính gửi|kính mời|căn cứ|thời gian\s*:|địa điểm\s*:)", RegexOptions.IgnoreCase)[0]
            .Trim(' ', '–', '-', '_', '*', ';');
        return subject.Length is 0 or > 1000 ? "" : char.ToUpperInvariant(subject[0]) + subject[1..];
    }
}
