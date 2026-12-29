using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class DateFilterDialog : Window
{
    private sealed record FieldChoice(DateField Field, string Label);
    private readonly HashSet<DatePicker> invalidCalendarDates = new();

    internal DateFilter? Result { get; private set; }

    internal DateFilterDialog(bool petitions, DateFilter? current, bool issuedOnly = false)
    {
        InitializeComponent();
        var fields = issuedOnly ? new[] { DateField.Issued } : petitions ? new[] { DateField.Received, DateField.Due, DateField.Completed } : new[] { DateField.Due, DateField.Issued, DateField.Completed };
        var choices = fields.Select(field => new FieldChoice(field, DateFilter.FieldLabel(field, petitions))).ToArray();
        FieldBox.ItemsSource = choices;
        FieldBox.SelectedItem = choices.FirstOrDefault(choice => choice.Field == current?.Field) ?? choices[0];
        MonthBox.ItemsSource = Enumerable.Range(1, 12).ToArray();
        var start = current?.Start ?? WorkItem.Today;
        var end = current?.End ?? start;
        StartBox.SelectedDate = start.ToDateTime(TimeOnly.MinValue);
        EndBox.SelectedDate = end.ToDateTime(TimeOnly.MinValue);
        YearBox.Text = start.Year.ToString(CultureInfo.InvariantCulture);
        MonthBox.SelectedIndex = start.Month - 1;
        PeriodBox.SelectedIndex = (int)(current?.Period ?? DatePeriod.Month);
        ResetButton.IsEnabled = current is not null;
    }

    private void PeriodChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DaysPanel is null) return;
        var period = (DatePeriod)PeriodBox.SelectedIndex;
        DaysPanel.Visibility = period is DatePeriod.Day or DatePeriod.Range ? Visibility.Visible : Visibility.Collapsed;
        EndPanel.Visibility = period == DatePeriod.Range ? Visibility.Visible : Visibility.Collapsed;
        FirstDateLabel.Content = period == DatePeriod.Range ? "Từ ngày" : "Ngày";
        CalendarParts.Visibility = period is DatePeriod.Month or DatePeriod.Year ? Visibility.Visible : Visibility.Collapsed;
        MonthPanel.Visibility = period == DatePeriod.Month ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
        invalidCalendarDates.Clear();
    }

    private void InvalidCalendarDate(object? sender, DatePickerDateValidationErrorEventArgs e)
    {
        if (sender is DatePicker picker) invalidCalendarDates.Add(picker);
        ShowError("Nhập ngày theo dạng dd/mm/yyyy hoặc chọn một ngày trên lịch.");
    }

    private void CalendarDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DatePicker picker) invalidCalendarDates.Remove(picker);
        if (ErrorText is not null && invalidCalendarDates.Count == 0) ErrorText.Visibility = Visibility.Collapsed;
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        var field = ((FieldChoice)FieldBox.SelectedItem).Field;
        var period = (DatePeriod)PeriodBox.SelectedIndex;
        DateOnly start;
        DateOnly end;
        if (period is DatePeriod.Day or DatePeriod.Range)
        {
            if (invalidCalendarDates.Count > 0)
            {
                invalidCalendarDates.Clear();
                return;
            }
            if (StartBox.SelectedDate is not { } first || (period == DatePeriod.Range && EndBox.SelectedDate is null))
            {
                ShowError(period == DatePeriod.Range ? "Chọn ngày bắt đầu và ngày kết thúc." : "Chọn ngày cần lọc.");
                return;
            }
            start = DateOnly.FromDateTime(first);
            end = period == DatePeriod.Range ? DateOnly.FromDateTime(EndBox.SelectedDate!.Value) : start;
            if (end < start)
            {
                ShowError("Ngày kết thúc phải từ ngày bắt đầu trở đi.");
                return;
            }
        }
        else
        {
            if (!int.TryParse(YearBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year is < 1 or > 9999)
            {
                ShowError("Nhập năm từ 1 đến 9999.");
                return;
            }
            var firstMonth = period == DatePeriod.Year ? 1 : (int)MonthBox.SelectedItem;
            var lastMonth = period == DatePeriod.Year ? 12 : firstMonth;
            start = new DateOnly(year, firstMonth, 1);
            end = new DateOnly(year, lastMonth, DateTime.DaysInMonth(year, lastMonth));
        }
        Result = new DateFilter(field, period, start, end);
        DialogResult = true;
    }

    private void Reset(object sender, RoutedEventArgs e) => DialogResult = true;

    private void ShowError(string text)
    {
        ErrorText.Text = text;
        ErrorText.Visibility = Visibility.Visible;
    }
}
