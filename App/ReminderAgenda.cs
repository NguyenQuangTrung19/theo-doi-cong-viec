using System;
using System.Collections.Generic;
using System.Linq;

namespace DangUy;

internal enum ReminderAudience { All, Tasks, Petitions }

internal sealed record ReminderEntry(object Item, DateOnly Due, DeadlineState State)
{
    public bool IsPetition => Item is Petition;

    public string DeadlineLabel(DateOnly today) => State switch
    {
        DeadlineState.Overdue => $"Quá hạn {today.DayNumber - Due.DayNumber} ngày",
        DeadlineState.Today => "Đến hạn hôm nay",
        _ => $"Còn {Due.DayNumber - today.DayNumber} ngày"
    };
}

internal sealed record ReminderCounts(int Overdue, int Today, int Upcoming)
{
    public int Total => Overdue + Today + Upcoming;

    public string Summary => Total == 0 ? "Không có hồ sơ cần nhắc" :
        $"{Overdue} quá hạn  ·  {Today} hôm nay  ·  {Upcoming} trong 1–7 ngày";
}

internal static class ReminderAgenda
{
    public static bool IsDue(DeadlineState state) => state is
        DeadlineState.Overdue or DeadlineState.Today or DeadlineState.Urgent or DeadlineState.Soon;

    public static ReminderEntry[] Build(IEnumerable<WorkItem> tasks, IEnumerable<Petition> petitions, DateOnly today)
    {
        var entries = new List<ReminderEntry>();
        foreach (var item in tasks)
        {
            var state = item.Deadline(today);
            if (item.Due is { } due && IsDue(state)) entries.Add(new ReminderEntry(item, due, state));
        }
        foreach (var petition in petitions)
        {
            if (petition.IsCompleted || petition.Deadline is not { } due) continue;
            var state = WorkItem.DateState(due, today);
            if (IsDue(state)) entries.Add(new ReminderEntry(petition, due, state));
        }
        return entries.OrderBy(entry => entry.State).ThenBy(entry => entry.Due).ToArray();
    }

    public static ReminderCounts Count(IEnumerable<ReminderEntry> entries) =>
        new(entries.Count(entry => entry.State == DeadlineState.Overdue), entries.Count(entry => entry.State == DeadlineState.Today),
            entries.Count(entry => entry.State is DeadlineState.Urgent or DeadlineState.Soon));
}
