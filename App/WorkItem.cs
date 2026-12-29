using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace DangUy;

internal enum WorkScope { Unit, Office }
internal enum WorkOrigin { Unassigned, CityPartyCommittee, Commune }
internal enum WorkState { Active, Paused, Cancelled }
internal enum DeadlineState { Overdue, Today, Urgent, Soon, Later, Unscheduled, Completed, Paused, Cancelled }

internal sealed record WorkItem : IRegisterEntry
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly TimeZoneInfo LocalZone = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public WorkScope Scope { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomScope { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public WorkOrigin Origin { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomOrigin { get; init; }
    public string Code { get; init; } = "";
    public string Title { get; init; } = "";
    public string Category { get; init; } = "";
    public string Owners { get; init; } = "";
    public DateOnly? Issued { get; init; }
    public DateOnly? Due { get; init; }
    public string DueNote { get; init; } = "";
    public DateOnly? Completed { get; init; }
    public string CompletionNote { get; init; } = "";
    public WorkState State { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomStatus { get; init; }
    public string Result { get; init; } = "";
    public string Description { get; init; } = "";
    public string SourceSheet { get; init; } = "";
    public int SourceRow { get; init; }
    public string SourceKey { get; init; } = "";

    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LocalZone).Date);
    public static string Format(DateOnly? date) => date?.ToString("dd/MM/yyyy", Vietnamese) ?? "";
    public static string ScopeLabel(WorkScope scope) => scope == WorkScope.Unit ? "Đơn vị" : "Văn phòng";
    public static string ScopeName(WorkScope scope) => scope == WorkScope.Unit ? "Theo đơn vị" : "Văn phòng Đảng ủy";
    public static string OriginName(WorkOrigin origin) => origin switch
    {
        WorkOrigin.CityPartyCommittee => "Thành ủy",
        WorkOrigin.Commune => "Xã",
        _ => "Chưa phân loại"
    };
    public static string StateName(WorkState state) => state switch
    {
        WorkState.Paused => "Tạm hoãn",
        WorkState.Cancelled => "Hủy",
        _ => "Tiếp tục theo dõi"
    };
    public static string[] SplitOwners(string value) => value.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    public string ScopeChoice => CustomScope ?? ScopeName(Scope);
    public string ScopeDisplay => CustomScope ?? ScopeLabel(Scope);
    public string OriginLabel => CustomOrigin ?? OriginName(Origin);
    public string StateChoice => CustomStatus ?? StateName(State);
    public string Party => Owners.Length == 0 ? "Chưa phân công" : Owners;
    public string DueLabel => Due is { } date ? Format(date) : DueNote.Length > 0 ? DueNote : "Chưa có hạn";
    public string Reference => Code.Length == 0 ? "Chưa có số văn bản" : Code;
    public string SourceLabel => SourceRow == 0 ? "Tạo trong ứng dụng" : $"{SourceSheet}, dòng {SourceRow}";

    public static bool IsCompletionDateValid(DateOnly? completed, DateOnly? issued) =>
        completed is null || issued is null || completed >= issued;

    public bool HasCompletionIssue => !IsCompletionDateValid(Completed, Issued);
    public bool NeedsReview() => HasCompletionIssue || CompletionNote.Length > 0 || (Due is null && DueNote.Length > 0);

    public DeadlineState Deadline(DateOnly today)
    {
        if (State == WorkState.Cancelled) return DeadlineState.Cancelled;
        if (State == WorkState.Paused) return DeadlineState.Paused;
        if (Completed.HasValue && !HasCompletionIssue) return DeadlineState.Completed;
        return DateState(Due, today);
    }

    internal static DeadlineState DateState(DateOnly? date, DateOnly today)
    {
        if (date is not { } due) return DeadlineState.Unscheduled;
        var days = due.DayNumber - today.DayNumber;
        return days switch
        {
            < 0 => DeadlineState.Overdue,
            0 => DeadlineState.Today,
            <= 3 => DeadlineState.Urgent,
            <= 7 => DeadlineState.Soon,
            _ => DeadlineState.Later
        };
    }

    public string DeadlineLabel(DateOnly today) => Deadline(today) switch
    {
        DeadlineState.Overdue => $"Quá hạn {today.DayNumber - Due!.Value.DayNumber} ngày",
        DeadlineState.Today => "Đến hạn hôm nay",
        DeadlineState.Urgent or DeadlineState.Soon => $"Còn {Due!.Value.DayNumber - today.DayNumber} ngày",
        DeadlineState.Completed when Due is { } due && Completed is { } done && done > due => $"Hoàn thành trễ {done.DayNumber - due.DayNumber} ngày",
        DeadlineState.Completed => "Đã hoàn thành",
        DeadlineState.Paused => "Tạm hoãn",
        DeadlineState.Cancelled => "Đã hủy",
        DeadlineState.Unscheduled => "Chưa có hạn cụ thể",
        _ => "Đang thực hiện"
    };

    public string ProgressLabel(DateOnly today)
    {
        var deadline = Deadline(today);
        var label = DeadlineLabel(today);
        if (CustomStatus is not { } status || deadline == DeadlineState.Completed) return label;
        return deadline is DeadlineState.Paused or DeadlineState.Cancelled ? status : $"{status} · {label}";
    }

    public static string SearchKey(string text)
    {
        var decomposed = text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        return string.Concat(decomposed.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark));
    }
}
