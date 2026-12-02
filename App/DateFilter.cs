using System;
using System.Globalization;

namespace DangUy;

internal enum DateField { Due, Issued, Completed, Received }
internal enum DatePeriod { Day, Month, Year, Range }

internal sealed record DateFilter(DateField Field, DatePeriod Period, DateOnly Start, DateOnly End)
{
    public bool Matches(DateOnly? day) => day is { } value && value >= Start && value <= End;

    public static string FieldLabel(DateField field, bool petitions) => field switch
    {
        DateField.Due => petitions ? "Hạn giải quyết" : "Hạn hoàn thành",
        DateField.Issued => "Ngày ban hành",
        DateField.Completed => "Ngày hoàn thành",
        _ => "Ngày nhận"
    };

    public string Label(bool petitions)
    {
        var period = Period switch
        {
            DatePeriod.Month => Start.ToString("MM/yyyy", CultureInfo.InvariantCulture),
            DatePeriod.Year => Start.Year.ToString(CultureInfo.InvariantCulture),
            DatePeriod.Range => $"{WorkItem.Format(Start)} – {WorkItem.Format(End)}",
            _ => WorkItem.Format(Start)
        };
        return $"{FieldLabel(Field, petitions)} · {period}";
    }
}
