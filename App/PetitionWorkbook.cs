using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace DangUy;

internal static class PetitionWorkbook
{
    public const string DefaultFileName = "Theo doi don, thu.xlsx";

    public static string? FindDefault(string folder)
    {
        DirectoryInfo? directory = new(folder);
        for (var level = 0; level <= 2 && directory is not null; level++, directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, DefaultFileName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static IReadOnlyList<Petition> Read(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(stream);
        var result = new List<Petition>();
        foreach (var sheet in workbook.Worksheets.Where(HasHeaders))
            ReadSheet(sheet, result);
        if (result.Count == 0)
            throw new InvalidDataException("Không tìm thấy hồ sơ trong bảng Theo dõi giải quyết đơn thư.");
        return result;
    }

    private static bool HasHeaders(IXLWorksheet sheet) =>
        Key(Text(sheet.Cell("A4"))) == "stt" &&
        Key(Text(sheet.Cell("B4"))) == "ngay nhan" &&
        Key(Text(sheet.Cell("D4"))) == "noi dung vu viec" &&
        Key(Text(sheet.Cell("F4"))) == "huong xu ly" &&
        Key(Text(sheet.Cell("I4"))) == "thoi han giai quyet" &&
        Key(Text(sheet.Cell("K4"))) == "tien do";

    private static void ReadSheet(IXLWorksheet sheet, List<Petition> result)
    {
        Petition? current = null;
        var steps = new List<PetitionStep>();
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        var sheetKey = sheet.Name.Trim().ToUpperInvariant();

        void FinishPetition()
        {
            if (current is null) return;
            var populated = steps.Where(step => step.HasDetails).ToArray();
            result.Add(populated.Length == 0 ? current : current with { Steps = populated });
            current = null;
            steps.Clear();
        }

        foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents).Where(row => row.RowNumber() >= 6).OrderBy(row => row.RowNumber()))
        {
            var line = row.RowNumber();
            if (line == 6 && Enumerable.Range(2, 10).All(index => Text(row.Cell(index)) == index.ToString())) continue;
            var number = Text(row.Cell(1));
            var received = Text(row.Cell(2));
            var sender = Text(row.Cell(3));
            var content = Text(row.Cell(4));
            var category = Text(row.Cell(5));
            var progressCell = row.Cell(11);
            var progress = Text(progressCell);
            var step = new PetitionStep
            {
                Accepted = Text(row.Cell(6)), Returned = Text(row.Cell(7)), Referred = Text(row.Cell(8)),
                DeadlineText = Text(row.Cell(9)), Note = Text(row.Cell(10)), Progress = progress
            };
            if (received.Length + sender.Length + content.Length + category.Length > 0 || (number.Length > 0 && step.HasDetails))
            {
                FinishPetition();
                var key = number.Length > 0 ? $"stt:{number.ToUpperInvariant()}" : UnnumberedKey(received, sender, content, category, occurrences);
                if (!numbers.Add(key))
                    throw new InvalidDataException($"Trùng STT {number} ở sheet {sheet.Name}, dòng {line}.");
                current = new Petition
                {
                    Number = number, ReceivedText = received, Sender = sender, Content = content, Category = category,
                    SourceSheet = sheet.Name, FirstRow = line, LastRow = line, SourceKey = $"{sheetKey}\n{key}"
                };
            }
            else if (!step.HasDetails)
            {
                continue;
            }
            else if (current is null || current.LastRow != line - 1)
            {
                throw new InvalidDataException($"Không xác định được hồ sơ của bước xử lý ở sheet {sheet.Name}, dòng {line}.");
            }
            else if (progress.Length == 0 && progressCell.IsMerged())
            {
                step = step with { Progress = Text(progressCell.MergedRange().FirstCell()) };
            }

            steps.Add(step);
            current = current with { LastRow = line };
        }
        FinishPetition();
    }

    private static string UnnumberedKey(string received, string sender, string content, string category, Dictionary<string, int> occurrences)
    {
        var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { received, sender, content, category })));
        var occurrence = occurrences.GetValueOrDefault(signature) + 1;
        occurrences[signature] = occurrence;
        return $"no-stt:{signature}:{occurrence}";
    }

    private static string Key(string text) =>
        string.Join(' ', WorkItem.SearchKey(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Text(IXLCell cell)
    {
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        return value.IsDateTime ? WorkItem.Format(DateOnly.FromDateTime(value.GetDateTime())) : value.ToString().Trim();
    }
}
