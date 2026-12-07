using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DangUy;

public partial class MainWindow
{
    private DateFilter? workDates;
    private DateFilter? petitionDates;

    private static bool MatchesWorkDates(WorkItem item, DateFilter? filter) => filter is null || filter.Matches(filter.Field switch
    {
        DateField.Issued => item.Issued,
        DateField.Completed => item.Completed,
        _ => item.Due
    });

    private void EditWorkDates(object sender, RoutedEventArgs e)
    {
        var dialog = new DateFilterDialog(false, workDates) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        SetWorkDates(dialog.Result);
        Refresh();
    }

    private void EditPetitionDates(object sender, RoutedEventArgs e)
    {
        var dialog = new DateFilterDialog(true, petitionDates) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        SetPetitionDates(dialog.Result);
        RefreshPetitions();
    }

    private void SetWorkDates(DateFilter? filter)
    {
        workDates = filter;
        ShowDateFilter(WorkDatesButton, WorkDateSummary, filter?.Label(false));
    }

    private void SetPetitionDates(DateFilter? filter)
    {
        petitionDates = filter;
        var label = filter?.Label(true);
        ShowDateFilter(PetitionDatesButton, PetitionDateSummary, label);
        ShowDateFilter(PetitionDashboardDatesButton, PetitionDashboardDateSummary, label);
    }

    private void ShowDateFilter(Button button, TextBlock summary, string? label)
    {
        button.Background = (Brush)FindResource(label is null ? "Surface" : "SelectedTint");
        button.ToolTip = label;
        summary.Text = label ?? "";
        summary.Visibility = VisibleIf(label is not null);
    }

    internal void VerifyWorkDates()
    {
        var date = items.First(item => item.Issued.HasValue).Issued!.Value;
        var expected = items.Count(item => item.Issued == date);
        SetWorkDates(new DateFilter(DateField.Issued, DatePeriod.Day, date, date));
        Refresh();
        Verification.Require(WorkGrid.Items.Count == expected && TotalMetric.Text == expected.ToString(vietnamese) &&
            WorkDateSummary.Visibility == Visibility.Visible, "work dates filter the grid and dashboard");
        ClearFilters(this, new RoutedEventArgs());
        Verification.Require(TotalMetric.Text == items.Count.ToString(vietnamese) && WorkDateSummary.Visibility == Visibility.Collapsed,
            "clear filters removes the work date range");
    }
}
