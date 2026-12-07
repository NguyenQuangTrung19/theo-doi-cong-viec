using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DangUy;

internal static partial class Verification
{
    public static void Run(string workbook, string output, string? petitionWorkbook, bool verifyCloud = false)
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
        Require(!empty.WorkSelectAllBox.IsEnabled && !empty.PetitionSelectAllBox.IsEnabled,
            "select-all checkboxes are disabled for empty lists");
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
        VerifyStatisticsReports(output);
        System.Threading.Tasks.Task.Run(() => VerifySharedData(output)).GetAwaiter().GetResult();
        VerifySharingUi(output);
        if (verifyCloud)
            System.Threading.Tasks.Task.Run(() => VerifyCloudData(output)).GetAwaiter().GetResult();

        database.Save(fixture, null);
        var backup = Path.Combine(output, $"backup-{Guid.NewGuid():N}.db");
        database.Backup(backup);
        var completed = fixture with { Completed = today };
        database.Save(completed, fixture);
        Require(database.Load().Single(item => item.Id == fixture.Id).Completed == today && database.History(fixture.Id).Count == 2, "edits and history persist");
        database.Restore(backup);
        Require(database.Load().Single(item => item.Id == fixture.Id).Completed is null && database.History(fixture.Id).Count == 1, "backup was restored");
        VerifyRecordDeletion(database, source[0], fixture);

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
        var heading = window.PageHeading.TransformToVisual(window).TransformBounds(new Rect(window.PageHeading.RenderSize));
        var reportButton = window.ReportButton.TransformToVisual(window).TransformBounds(new Rect(window.ReportButton.RenderSize));
        Require(heading.Right <= reportButton.Left, "dashboard title fits beside the export button at minimum width");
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
            "\nPassed: statistics report selections, totals, PDF pagination, and editable DOCX structure for tasks and petitions." +
            "\nPassed: shared Windows host, two authenticated clients, concurrent edit protection, and reconnect after restart." +
            (verifyCloud ? "\nPassed: Cloudflare D1 emulator, encrypted migration, both devices working independently, concurrent changes and backup." : "") +
            "\nPassed: row-header selection checkboxes, bulk deletion and undo for tasks and petitions, history restoration, and Excel reimport." +
            (petitionCount is null ? "" : $"\nPassed: Excel import of {petitionCount} petitions, reimport, editor, deleting the last processing step, legacy backup restore, dashboard and filters."));
    }

    private static void VerifyStatisticsReports(string output)
    {
        var day = WorkItem.Today;
        var database = new WorkStore(Path.Combine(output, $"reports-{Guid.NewGuid():N}.db"));
        database.Initialize();
        for (var index = 1; index <= 12; index++)
        {
            database.Save(new WorkItem
            {
                Code = $"BC-{index:00}", Title = $"Rà soát tiến độ thực hiện nhiệm vụ số {index:00}",
                Owners = "Nguyễn Văn An", Issued = day, Due = day.AddDays(index - 4),
                Completed = index % 3 == 0 ? day : null,
                Description = "Đối chiếu nội dung báo cáo với kế hoạch đã được thống nhất."
            }, null);
            database.SavePetition(new Petition
            {
                Number = $"KN-{index:00}", ReceivedText = WorkItem.Format(day), Sender = "Trần Thị Ánh",
                Category = "Kiến nghị", Content = $"Hồ sơ {index:00} đề nghị kiểm tra việc cập nhật thông tin trong sổ theo dõi.",
                Steps = [new() { DeadlineText = WorkItem.Format(day.AddDays(index - 4)),
                    Progress = index % 3 == 0 ? "Đã giải quyết" : "Đang xác minh",
                    Note = "Đã tiếp nhận tài liệu và chuyển bộ phận phụ trách." }]
            });
        }

        var window = new MainWindow(database, verification: true) { WindowState = WindowState.Normal };
        window.Show();
        window.SearchBox.Text = "BC-01";
        window.PetitionSearch.Text = "kn-02";
        var firstTask = window.CreateStatisticsReport(false, null);
        var secondPetition = window.CreateStatisticsReport(true, null);
        Require(firstTask.Entries.Single().Title.Contains("01") && firstTask.Selection.Contains("BC-01") &&
            secondPetition.Entries.Single().Title.Contains("02") && secondPetition.Selection.Contains("kn-02"),
            "current statistics reports respect each list's search");
        var dates = new DateFilter(DateField.Issued, DatePeriod.Day, day, day);
        var workReport = window.CreateStatisticsReport(false, dates);
        var petitionReport = window.CreateStatisticsReport(true, dates with { Field = DateField.Received, Period = DatePeriod.Range, End = day.AddDays(2) });
        Require(workReport.Entries.Length == 12 && petitionReport.Entries.Length == 12 &&
            workReport.Metrics[1].Count == 4 && petitionReport.Metrics[1].Count == 4 &&
            workReport.Metrics.Skip(1).Sum(metric => metric.Count) == workReport.Entries.Length &&
            window.CreateStatisticsReport(false, dates with { Start = day.AddDays(-1), End = day.AddDays(-1) }).Entries.Length == 0,
            "independent date selection, inclusive range, completed counts, and empty reports");

        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = window.OwnedWindows.OfType<ReportExportDialog>().Single();
            Require(dialog.Report?.Entries.Length == 1 && dialog.ReportType.SelectedIndex == 0 && !dialog.IsWord,
                "report dialog opens from the dashboard with current filters");
            dialog.ReportType.SelectedIndex = 1;
            dialog.FileFormat.SelectedIndex = 1;
            Require(dialog.Report?.Entries.Single().Title.Contains("02") == true && dialog.IsWord, "report type and format can be selected");
            CaptureWindow(dialog, Path.Combine(output, "report-dialog.png"));
            dialog.DataScope.SelectedIndex = 1;
            Require(dialog.DatesButton.IsVisible && !dialog.SaveButton.IsEnabled, "a separate report period requires dates");
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var periods = dialog.OwnedWindows.OfType<DateFilterDialog>().Single();
                periods.PeriodBox.SelectedIndex = (int)DatePeriod.Day;
                periods.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            dialog.DatesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(dialog.SaveButton.IsEnabled && dialog.Report?.Entries.Length == 12 &&
                window.CreateStatisticsReport(true, null).Entries.Length == 1, "date selection enables export without changing the list filters");
            dialog.Close();
        }));
        window.ReportButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Close();

        foreach (var report in new[] { workReport, petitionReport })
        {
            var pdf = Path.Combine(output, report.FileName + ".pdf");
            var docx = Path.Combine(output, report.FileName + ".docx");
            System.Threading.Tasks.Task.Run(() =>
            {
                StatisticsReportExport.Save(pdf, report, false);
                StatisticsReportExport.Save(docx, report, true);
            }).GetAwaiter().GetResult();
            using var pages = PdfSharp.Pdf.IO.PdfReader.Open(pdf, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            Require(pages.PageCount > 1, "PDF report paginates long lists");
            using var word = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(docx, false);
            var error = new DocumentFormat.OpenXml.Validation.OpenXmlValidator(DocumentFormat.OpenXml.FileFormatVersions.Office2016)
                .Validate(word).FirstOrDefault();
            Require(error is null, $"DOCX report schema is valid: {error?.Description}");
            var text = word.MainDocumentPart!.Document.Body!.InnerText;
            Require(report.Entries.All(entry => text.Contains(entry.Title)), "DOCX contains all exported entries as editable text");
        }
    }

    internal static void VerifySelectionCheckboxes(DataGrid grid, CheckBox selectAll, TextBlock summary, Action refresh)
    {
        grid.UpdateLayout();
        Require(selectAll.IsVisible && selectAll.IsEnabled && selectAll.IsChecked == false, "populated lists show an unchecked select-all box");
        var sample = grid.Items.Cast<object>().Take(8).Append(grid.Items[grid.Items.Count - 1]).Distinct().ToArray();
        foreach (var item in sample)
        {
            var checkbox = RowCheckbox(item);
            Require(checkbox.IsChecked == false, "each row starts unchecked");
            Toggle(checkbox);
            Require(checkbox.IsChecked == true, "the row checkbox marks its row");
        }
        Require(summary.Text == $"Đã tích {sample.Length} dòng" && selectAll.IsChecked == (grid.Items.Count == sample.Length ? true : (bool?)null),
            "row checks accumulate beyond one viewport and update the header");

        grid.SelectedItem = grid.Items[grid.Items.Count / 2];
        grid.UnselectAll();
        Require(RowCheckbox(sample[0]).IsChecked == true && summary.Text == $"Đã tích {sample.Length} dòng",
            "changing and clearing the focused row does not clear earlier checks");

        refresh();
        var first = grid.Items[0];
        Require(summary.Text == $"Đã tích {sample.Length} dòng" && RowCheckbox(first).IsChecked == true,
            "refreshing the list preserves checks on the same records");

        Toggle(RowCheckbox(first));
        Require(summary.Text == $"Đã tích {sample.Length - 1} dòng" && RowCheckbox(first).IsChecked == false,
            "unchecking one row leaves the other checked rows marked");
        Toggle(selectAll);
        Require(selectAll.IsChecked == true && RowCheckbox(first).IsChecked == true && summary.Text == $"Đã tích {grid.Items.Count} dòng",
            "selecting all also selects rows beyond the viewport");
        Toggle(selectAll);
        Require(selectAll.IsChecked == false && RowCheckbox(first).IsChecked == false && grid.SelectedItems.Count == 0,
            "selecting all a second time clears all rows");

        CheckBox RowCheckbox(object item)
        {
            grid.ScrollIntoView(item);
            grid.UpdateLayout();
            var row = (DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(item);
            var header = FindRowHeader(row)!;
            return (CheckBox)header.Template.FindName("SelectRowBox", header);
        }

        static DataGridRowHeader? FindRowHeader(DependencyObject node)
        {
            if (node is DataGridRowHeader header) return header;
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(node); index++)
                if (FindRowHeader(VisualTreeHelper.GetChild(node, index)) is { } match) return match;
            return null;
        }

        static void Toggle(CheckBox control) =>
            ((IToggleProvider)new CheckBoxAutomationPeer(control).GetPattern(PatternInterface.Toggle)).Toggle();
    }

    private static void VerifyRecordDeletion(WorkStore store, WorkItem imported, WorkItem kept)
    {
        var petition = new Petition
        {
            Id = imported.Id, Content = "Hồ sơ kiểm tra xóa", SourceKey = "verify:delete",
            Steps = [new PetitionStep { Note = "Ghi chú bước xử lý đã lưu" }]
        };
        var otherPetition = new Petition { Content = "Hồ sơ xóa cùng lúc" };
        var keptPetition = new Petition { Content = "Hồ sơ kiểm tra giữ lại" };
        var otherWork = new WorkItem { Title = "Nhiệm vụ xóa cùng lúc" };
        store.ImportPetitions(new[] { petition });
        store.SavePetition(otherPetition);
        store.SavePetition(keptPetition);
        store.Save(otherWork, null);
        var edited = imported with { Result = "Kết quả đã lưu" };
        store.Save(edited, imported);

        var workIds = new[] { imported.Id, otherWork.Id };
        var originalHistory = store.History(imported.Id);
        Require(store.DeleteWork(workIds) == 2 && store.Load().All(item => !workIds.Contains(item.Id)) &&
            workIds.All(id => store.History(id).Count == 0) && store.Load().Contains(kept) &&
            store.History(kept.Id).Count == 1 && store.LoadPetitions().Count == 3,
            "bulk task deletion removes the selected tasks and their histories only");
        Require(store.DeleteWork(workIds) == 0, "repeating a deletion counts only existing tasks");
        Require(store.DeletePetitions([petition.Id, otherPetition.Id]) == 2 &&
            store.LoadPetitions().Single().Id == keptPetition.Id && store.Load().Contains(kept),
            "bulk petition deletion preserves unselected petitions and tasks");
        Require(store.HasDeletedWork() && store.HasDeletedPetitions() && store.UndoWorkDeletion() == 2 &&
            store.Load().Contains(edited) && store.Load().Contains(otherWork) && store.History(imported.Id).SequenceEqual(originalHistory) &&
            !store.HasDeletedWork() && store.HasDeletedPetitions() && store.Import([imported]) == 0,
            "task undo restores the full batch, edits, original source identity and history without consuming petition undo");
        Require(store.UndoPetitionDeletion() == 2 && !store.HasDeletedPetitions() && store.LoadPetitions().Count == 3 &&
            store.LoadPetitions().Single(item => item.Id == petition.Id).Steps.SequenceEqual(petition.Steps),
            "petition undo restores the full batch and processing steps");
        Require(store.DeleteWork(workIds) == 2 && store.DeleteWork([kept.Id]) == 1 && store.UndoWorkDeletion() == 1 &&
            store.Load().Contains(kept) && store.Load().All(item => !workIds.Contains(item.Id)), "only the latest task deletion is undone");
        Require(store.Import([imported]) == 1, "a task from an older deletion can still be reimported");
        store.Save(otherWork, null);
        Require(store.DeleteWork(workIds) == 2, "both tasks are available for a new deletion batch");
        var reimported = imported with { Id = Guid.NewGuid().ToString("N") };
        Require(store.Import([reimported]) == 1, "a deleted Excel record can be reimported before attempting undo");
        try
        {
            store.UndoWorkDeletion();
            throw new InvalidOperationException("Undo should detect the existing Excel record.");
        }
        catch (InvalidOperationException error) when (error.InnerException is SqliteException)
        {
            Require(store.HasDeletedWork() && store.Load().Contains(reimported) && store.Load().All(item => !workIds.Contains(item.Id)),
                "a conflicting undo preserves the current records and the complete deletion batch");
        }
        Require(store.DeletePetitions([petition.Id]) == 1, "petitions can be deleted again after undo");
        Require(store.ImportPetitions(new[] { petition }) == 1, "deleted petitions can be reimported");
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

        var removal = new PetitionEditor(original, Array.Empty<Petition>(), new SelectionCatalog(store)) { Owner = window };
        removal.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            removal.RemoveStepButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(removal.StepBox.Items.Count == 1 && removal.DeadlineBox.Text == original.Steps[1].DeadlineText,
                "removing one step keeps the other step editable");
            removal.RemoveStepButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(removal.StepBox.Items.Count == 0 && !removal.RemoveStepButton.IsEnabled && removal.EmptySteps.IsVisible,
                "removing the last step shows the empty state");
            removal.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        Require(removal.ShowDialog() == true && removal.Result is { Steps.Length: 0, Deadline: null },
            "the petition remains editable and saves without steps or a deadline");
        store.SavePetition(removal.Result!);
        Require(store.LoadPetitions().Single(item => item.Id == original.Id).Steps.Length == 0, "step removal persists");
        store.DeletePetitions([original.Id]);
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
