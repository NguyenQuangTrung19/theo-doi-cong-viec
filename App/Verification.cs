using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DangUy;

internal static class Verification
{
    public static void Run(string workbook, string output, string? petitionWorkbook)
    {
        var source = WorkbookData.Read(workbook);

        var database = new WorkStore(Path.Combine(output, $"verify-{Guid.NewGuid():N}.db"));
        database.Initialize();
        database.Initialize();
        Require(database.Load().Count == 0 && database.LoadPetitions().Count == 0, "a fresh database is empty");
        Require(typeof(App).Assembly.GetManifestResourceNames().All(name => !name.EndsWith(".InitialWork", StringComparison.OrdinalIgnoreCase)), "assembly has no initial work data");
        var empty = new MainWindow(database, verification: true);
        Require(empty.TotalMetric.Text == "0" && empty.WorkGrid.Items.Count == 0 && empty.PetitionGrid.Items.Count == 0,
            "the first-run dashboard and both lists open empty");
        empty.Close();
        Require(database.Import(source) == source.Count && database.Load().ToHashSet().SetEquals(source) &&
            database.Import(WorkbookData.Read(workbook)) == 0, "task Excel import preserves all rows and skips duplicates");

        var today = new DateOnly(2024, 1, 15);
        var fixture = new WorkItem { Title = "Kiểm tra lưu", Due = today, Issued = today.AddDays(-5) };
        Require(fixture.Deadline(today) == DeadlineState.Today, "due today");
        Require((fixture with { Due = today.AddDays(-1) }).Deadline(today) == DeadlineState.Overdue, "overdue by one day");
        Require((fixture with { Due = today.AddDays(3) }).Deadline(today) == DeadlineState.Urgent, "three-day boundary");
        Require((fixture with { Due = today.AddDays(4) }).Deadline(today) == DeadlineState.Soon, "four-day boundary");
        Require((fixture with { Due = today.AddDays(7) }).Deadline(today) == DeadlineState.Soon, "seven-day boundary");
        Require((fixture with { Due = today.AddDays(8) }).Deadline(today) == DeadlineState.Later, "eight-day boundary");
        Require((fixture with { Due = null, DueNote = "Quý IV" }).Deadline(today) == DeadlineState.Unscheduled, "ambiguous date has no deadline");
        Require((fixture with { Completed = today, Due = today.AddDays(-1) }).DeadlineLabel(today) == "Hoàn thành trễ 1 ngày", "late completion");
        Require((fixture with { Completed = today.AddDays(1) }).Deadline(today) == DeadlineState.Today, "future completion is flagged");
        Require((fixture with { Completed = today.AddDays(-6) }).NeedsReview(today), "completion before issuance is flagged");
        Require((fixture with { State = WorkState.Paused }).Deadline(today) == DeadlineState.Paused, "paused work has no reminder");
        VerifyReminderAgenda(today);

        database.Save(fixture, null);
        var backup = Path.Combine(output, $"backup-{Guid.NewGuid():N}.db");
        database.Backup(backup);
        var completed = fixture with { Completed = today };
        database.Save(completed, fixture);
        Require(database.Load().Single(item => item.Id == fixture.Id).Completed == today && database.History(fixture.Id).Count == 2, "edits and history persist");
        database.Restore(backup);
        Require(database.Load().Single(item => item.Id == fixture.Id).Completed is null && database.History(fixture.Id).Count == 1, "backup was restored");

        var export = Path.Combine(output, "export.xlsx");
        var examples = new[] { fixture with { Origin = WorkOrigin.CityPartyCommittee }, fixture with { Origin = WorkOrigin.Commune }, fixture };
        WorkbookData.Export(export, examples, today);
        using (var document = new XLWorkbook(export))
        {
            var sheet = document.Worksheet(1);
            Require(sheet.LastRowUsed()!.RowNumber() == examples.Length + 1 && sheet.Cell("G2").DataType == XLDataType.DateTime, "export rows and typed dates");
            Require(sheet.Cell("N1").GetString() == "Nhiệm vụ từ" && sheet.Cell("N2").GetString() == "Thành ủy" &&
                sheet.Cell("N3").GetString() == "Xã" && sheet.Cell("N4").GetString() == "Chưa phân loại", "Excel export includes task source");
        }

        var clean = new WorkStore(Path.Combine(output, $"ui-{Guid.NewGuid():N}.db"));
        clean.Initialize();
        clean.Import(source);
        var petitionCount = petitionWorkbook is null ? (int?)null : VerifyPetitions(clean, petitionWorkbook, output);
        var window = new MainWindow(clean, verification: true);
        window.Show();
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Require(window.WindowState == WindowState.Maximized, "main window opens maximized");
        CaptureWindow(window, Path.Combine(output, "dashboard-maximized.png"));
        window.WindowState = WindowState.Normal;
        window.Width = 1200;
        window.Height = 780;
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.VerifyUi();
        window.WindowState = WindowState.Normal;
        window.VerifyWorkDates();
        VerifyDateDialog(window, output);
        VerifySelectionOptions(window, clean, output);
        window.UpdateLayout();
        if (petitionWorkbook is not null)
        {
            window.VerifyPetitionUi();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            Require(window.PetitionGrid.Columns.All(column => column.ActualWidth >= 40), "petition grid columns are visible after layout");
            CaptureWindow(window, Path.Combine(output, "petitions.png"));
            VerifyPetitionEditor(window, clean);
            window.DashboardNav.IsChecked = true;
            window.UpdateLayout();
        }
        CaptureWindow(window, Path.Combine(output, "dashboard.png"));
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.UpdateLayout();
        CaptureWindow(window, Path.Combine(output, "dashboard-compact.png"));
        window.Width = 1200;
        window.Height = 780;
        window.VerifyWorkOrigin();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        CaptureWindow(window, Path.Combine(output, "work-origin.png"));
        window.VerifyReminderPage();
        CaptureWindow(window, Path.Combine(output, "reminder-page.png"));
        window.Close();
        clean.SetSetting("notifications", "off");
        clean.SetSetting("last-notified", WorkItem.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        var trayWindow = new MainWindow(clean);
        trayWindow.Show();
        trayWindow.VerifyTray(output);
        File.WriteAllText(Path.Combine(output, "verification.log"), $"Passed: empty database, no embedded data, Excel import of {source.Count} tasks, reimport, task status, history, backup/restore, Excel export, dashboard and filters.\nPassed: task and petition deadline bands, reminder navigation, separate filtering, tray popup, preview, dismissal, and daily acknowledgment." +
            (petitionCount is null ? "" : $"\nPassed: Excel import of {petitionCount} petitions, reimport, editor, legacy backup restore, dashboard and filters."));
    }

    private static void VerifyReminderAgenda(DateOnly today)
    {
        var tasks = new[]
        {
            new WorkItem { Due = today.AddDays(-1) },
            new WorkItem { Due = today },
            new WorkItem { Due = today.AddDays(7) },
            new WorkItem { Due = today.AddDays(8) },
            new WorkItem { Due = today.AddDays(-1), Completed = today },
            new WorkItem { Due = today, State = WorkState.Paused },
            new WorkItem { Due = today, State = WorkState.Cancelled },
            new WorkItem()
        };
        var renewal = new PetitionStep { DeadlineText = $"Hạn cũ {WorkItem.Format(today.AddDays(-4))}, gia hạn đến {WorkItem.Format(today.AddDays(3))}" };
        var petitions = new[]
        {
            new Petition { Steps = new[] { renewal, new PetitionStep { DeadlineText = WorkItem.Format(today.AddDays(6)) } } },
            new Petition { Steps = new[] { renewal with { Progress = "Hoàn thành" } } },
            new Petition { Steps = new[] { new PetitionStep { DeadlineText = WorkItem.Format(today.AddDays(-2)) } } },
            new Petition { Steps = new[] { new PetitionStep { DeadlineText = WorkItem.Format(today.AddDays(8)) } } },
            new Petition()
        };
        var due = ReminderAgenda.Build(tasks, petitions, today);
        Require(ReminderAgenda.Count(due.Where(entry => !entry.IsPetition)) == new ReminderCounts(1, 1, 1), "eligible task reminders include the seven-day boundary");
        Require(ReminderAgenda.Count(due.Where(entry => entry.IsPetition)) == new ReminderCounts(1, 0, 1) &&
            due.Single(entry => entry.IsPetition && entry.State == DeadlineState.Urgent).Due == today.AddDays(3),
            "petition reminders count each unresolved case once with its pending or renewed deadline");
    }

    private static void VerifyDateDialog(MainWindow window, string output)
    {
        foreach (var period in Enum.GetValues<DatePeriod>())
        {
            var first = new DateOnly(2024, 2, 12);
            var last = new DateOnly(2024, 3, 3);
            var original = new DateFilter(DateField.Due, period, first, last);
            var dialog = new DateFilterDialog(false, original) { Owner = window };
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (period == DatePeriod.Range)
                {
                    dialog.PeriodBox.IsDropDownOpen = true;
                    var choices = (Popup)dialog.PeriodBox.Template.FindName("PART_Popup", dialog.PeriodBox);
                    Require(choices.IsOpen && dialog.PeriodBox.Items.Count == 4, "rounded selection offers all date modes");
                    dialog.PeriodBox.IsDropDownOpen = false;
                    dialog.EndBox.SelectedDate = first.AddDays(-1).ToDateTime(TimeOnly.MinValue);
                    dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(dialog.ErrorText.IsVisible && dialog.Result is null, "reversed date range is rejected");
                    dialog.EndBox.SelectedDate = last.ToDateTime(TimeOnly.MinValue);
                    dialog.StartBox.IsDropDownOpen = true;
                    var popup = (Popup)dialog.StartBox.Template.FindName("PART_Popup", dialog.StartBox);
                    Require(popup.IsOpen && popup.Child is Calendar, "rounded date selector opens a calendar");
                    dialog.StartBox.IsDropDownOpen = false;
                    CaptureWindow(dialog, Path.Combine(output, "date-range.png"));
                }
                dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Require(dialog.ShowDialog() == true && dialog.Result is { } result && result.Period == period &&
                result.Matches(first) && !result.Matches(null) && !result.Matches(result.Start.AddDays(-1)) && !result.Matches(result.End.AddDays(1)),
                $"inclusive {period} filter bounds");
            var selected = dialog.Result!;
            Require(period switch
            {
                DatePeriod.Day => selected.Start == first && selected.End == first,
                DatePeriod.Month => selected.Start == new DateOnly(2024, 2, 1) && selected.End == new DateOnly(2024, 2, 29),
                DatePeriod.Year => selected.Start == new DateOnly(2024, 1, 1) && selected.End == new DateOnly(2024, 12, 31),
                _ => selected.Start == first && selected.End == last
            }, $"correct calendar period for {period}");
        }
    }

    private static void VerifySelectionOptions(MainWindow window, WorkStore store, string output)
    {
        var catalog = new SelectionCatalog(store);
        var list = SelectionList.PetitionCategory;
        var source = new[] { "Đơn kiến nghị", "Đơn đề nghị" };
        var before = catalog.Options(list, source);
        var dialog = new SelectionOptionsDialog("Phân loại đơn", before, ownerNames: false) { Owner = window };
        dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            dialog.NewOption.Text = "Đơn phản ánh";
            dialog.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            dialog.Choices.SelectedItem = "Đơn kiến nghị";
            dialog.RemoveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CaptureWindow(dialog, Path.Combine(output, "selection-options.png"));
            dialog.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        Require(dialog.ShowDialog() == true, "selection option dialog saves");
        catalog.Apply(list, before, dialog.Result);
        var after = new SelectionCatalog(store).Options(list, source);
        Require(after.Contains("Đơn phản ánh") && !after.Contains("Đơn kiến nghị") && after.Contains("Đơn đề nghị"),
            "selection changes persist against record suggestions");
        catalog.Apply(list, after, before);
        Require(catalog.Options(list, source).SequenceEqual(before), "removed suggestions can be added back");
    }

    private static void VerifyPetitionEditor(MainWindow window, WorkStore store)
    {
        var original = new Petition
        {
            Content = "Kiểm tra chỉnh sửa hồ sơ",
            Steps = new[]
            {
                new PetitionStep { Progress = "Hoàn thành", Note = "Ghi chú bước đầu" },
                new PetitionStep { DeadlineText = "05/12/2026" }
            }
        };
        var editor = new PetitionEditor(original, Array.Empty<Petition>(), new SelectionCatalog(store)) { Owner = window };
        editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            editor.StepBox.SelectedIndex = 1;
            editor.ProgressBox.Text = "Hoàn thành";
            editor.StepBox.SelectedIndex = 0;
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }));
        Require(editor.ShowDialog() == true && editor.Result is { IsCompleted: true } saved &&
            saved.Steps[0].Note == original.Steps[0].Note && saved.Steps[1].DeadlineText == original.Steps[1].DeadlineText,
            "editor preserves other steps and saves progress across selection changes");
    }

    private static int VerifyPetitions(WorkStore clean, string workbook, string output)
    {
        var source = PetitionWorkbook.Read(workbook);
        var workCount = clean.Load().Count;
        Require(clean.LoadPetitions().Count == 0, "the task import leaves the petition list empty");

        var oldBackup = Path.Combine(output, $"legacy-petitions-{Guid.NewGuid():N}.db");
        clean.Backup(oldBackup);
        using (var legacy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = oldBackup, Pooling = false }.ToString()))
        {
            legacy.Open();
            using var command = legacy.CreateCommand();
            command.CommandText = "DROP TABLE petitions";
            command.ExecuteNonQuery();
        }
        Require(clean.ImportPetitions(source) == source.Count && clean.ImportPetitions(PetitionWorkbook.Read(workbook)) == 0, "petition import and reimport are idempotent");
        var imported = clean.LoadPetitions().ToDictionary(item => item.Id);
        Require(imported.Count == source.Count && source.All(item => imported[item.Id].Steps.SequenceEqual(item.Steps)), "all imported petition steps are retained");
        var saved = imported.Values.First();
        var updated = saved with { Steps = new[] { saved.Steps[0] with { Progress = "Hoàn thành" } } };
        clean.SavePetition(updated);
        Require(clean.ImportPetitions(source) == 0 && clean.LoadPetitions().Single(item => item.Id == saved.Id).IsCompleted, "reimport preserves edited progress");
        clean.SavePetition(new Petition { Content = "Kiểm tra thêm hồ sơ" });
        Require(clean.LoadPetitions().Count == source.Count + 1 && clean.Load().Count == workCount, "petitions and tasks are independent");
        var backup = Path.Combine(output, $"backup-petitions-{Guid.NewGuid():N}.db");
        clean.Backup(backup);
        clean.Restore(oldBackup);
        Require(clean.LoadPetitions().Count == 0 && clean.Load().Count == workCount, "legacy backup is upgraded on restore");
        clean.Restore(backup);
        Require(clean.LoadPetitions().Count == source.Count + 1 && clean.LoadPetitions().Single(item => item.Id == saved.Id).IsCompleted, "backup restores petition records and edits");
        clean.Restore(oldBackup);
        clean.ImportPetitions(source);
        return source.Count;
    }

    internal static void CaptureWindow(Window window, string path)
    {
        window.UpdateLayout();
        var visual = (FrameworkElement)window.Content;
        var bounds = new Rect(0, 0, visual.ActualWidth, visual.ActualHeight);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, bounds);
            var brush = new VisualBrush(visual) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds };
            context.DrawRectangle(brush, null, bounds);
        }
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png = File.Create(path);
        encoder.Save(png);
    }

    internal static void Require(bool check, string message)
    {
        if (!check) throw new InvalidOperationException($"Verification failed: {message}.");
    }
}
