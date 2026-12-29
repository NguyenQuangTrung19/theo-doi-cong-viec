using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DangUy;

internal enum PetitionFilter { All, Completed, Open, Soon, Overdue, CompletedOnTime, CompletedLate, CustomProgress }

internal sealed record PetitionStep
{
    private static readonly Regex DatePattern = new(@"\b(?:\d{4}-\d{1,2}-\d{1,2}|\d{1,2}[/.-]\d{1,2}[/.-](?:\d{4}|\d{2}))\b");
    private static readonly string[] DateFormats =
        { "d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "d/M/yy", "d-M-yy", "d.M.yy", "yyyy-M-d" };

    public string Accepted { get; init; } = "";
    public string Returned { get; init; } = "";
    public string Referred { get; init; } = "";
    public string DeadlineText { get; init; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? CompletedOn { get; init; }
    public string Note { get; init; } = "";
    public string Progress { get; init; } = "";

    public bool HasDetails => CompletedOn.HasValue || Accepted.Length + Returned.Length + Referred.Length + DeadlineText.Length + Note.Length + Progress.Length > 0;
    public bool IsCompleted => CompletedOn.HasValue || string.Join(' ', WorkItem.SearchKey(Progress).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        .TrimEnd('.') is "hoan thanh" or "da hoan thanh" or "da giai quyet";

    public static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    public DateOnly? Deadline => DatePattern.Matches(DeadlineText).Select(match => ParseDate(match.Value)).Max();

    public int? CompletionDelay() => CompletedOn is { } done && Deadline is { } due ? Math.Max(0, done.DayNumber - due.DayNumber) : null;

    public static string CompletionLabel(int? delay) => delay switch
    {
        > 0 => $"Hoàn thành trễ {delay} ngày",
        0 => "Hoàn thành đúng hạn",
        _ => "Hoàn thành"
    };
}

internal sealed record Petition : IRegisterEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Number { get; init; } = "";
    public string ReceivedText { get; init; } = "";
    public string Sender { get; init; } = "";
    public string Content { get; init; } = "";
    public string Category { get; init; } = "";
    public string SourceSheet { get; init; } = "";
    public int FirstRow { get; init; }
    public int LastRow { get; init; }
    public string SourceKey { get; init; } = "";
    public PetitionStep[] Steps { get; init; } = new[] { new PetitionStep() };

    public DateOnly? Received => PetitionStep.ParseDate(ReceivedText);
    public bool IsCompleted => Steps.Length > 0 && Steps.All(step => step.IsCompleted);

    [JsonIgnore]
    public DateOnly? CompletedOn => Steps.All(step => step.CompletedOn.HasValue) ? Steps.Max(step => step.CompletedOn) : null;

    public int? CompletionDelay()
    {
        if (!IsCompleted) return null;
        var delays = Steps.Select(step => step.CompletionDelay()).ToArray();
        var longest = delays.Max();
        return longest > 0 || delays.All(delay => delay.HasValue) ? longest : null;
    }

    public DateOnly? Deadline
    {
        get
        {
            var steps = IsCompleted ? Steps : Steps.Where(step => !step.IsCompleted);
            return IsCompleted ? steps.Max(step => step.Deadline) : steps.Min(step => step.Deadline);
        }
    }

    public string SourceLabel => FirstRow == 0 ? "Tạo trong ứng dụng" :
        FirstRow == LastRow ? $"{SourceSheet}, dòng {FirstRow}" : $"{SourceSheet}, dòng {FirstRow}–{LastRow}";

    public static bool Matches(PetitionFilter filter, bool completed, DateOnly? deadline, DateOnly today) => filter switch
    {
        PetitionFilter.Completed => completed,
        PetitionFilter.Open => !completed,
        PetitionFilter.Soon => !completed && deadline is { } due && due >= today && due <= today.AddDays(7),
        PetitionFilter.Overdue => !completed && deadline < today,
        _ => true
    };
}
