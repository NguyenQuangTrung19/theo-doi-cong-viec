using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DangUy;

internal static partial class Verification
{
    private static void VerifySubmissions(string output)
    {
        var path = Path.Combine(output, $"submissions-{Guid.NewGuid():N}.db");
        var store = new WorkStore(path);
        store.Initialize();
        store.Save(new WorkItem { Title = "Việc đã có" }, null);
        store.SavePetition(new Petition { Content = "Đơn đã có" });
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "DROP TABLE submissions; DROP TABLE submissions_deleted;";
            command.ExecuteNonQuery();
        }
        store.Initialize();
        Require(store.Load().Single().Title == "Việc đã có" && store.LoadPetitions().Single().Content == "Đơn đã có" &&
            store.LoadSubmissions().Count == 0, "opening an old database adds the register and preserves existing records");
        var day = new DateOnly(2026, 12, 10);
        var sample = new Submission
        {
            Number = "1", Code = "12-TTr/VP", Issued = day, Content = "Kế hoạch công tác năm 2027", Agency = "Văn phòng",
            StandingResult = "Thống nhất", StandingCommitteeResult = "Bổ sung dự toán",
            ExecutiveCommitteeResult = "Thông qua", Status = "Đã duyệt"
        };
        var excel = Path.Combine(output, "submissions.xlsx");
        SubmissionWorkbook.Export(Path.Combine(output, "Mau-Noi-dung-trinh.xlsx"), []);
        SubmissionWorkbook.Export(excel, [sample, new Submission { Number = "2", Code = "15-TTr/BT",
            Content = "Chương trình tập huấn quý I", Agency = "Ban tổ chức", Status = "Chờ họp" }]);
        var rows = SubmissionWorkbook.Read(excel);
        Require(rows[0] with { Id = sample.Id, SourceKey = "" } == sample && rows[1].Issued is null &&
            store.ImportSubmissions(rows) == 2 && store.ImportSubmissions(SubmissionWorkbook.Read(excel)) == 0,
            "all nine register fields round-trip through Excel and reimport skips duplicates");
        var backup = Path.Combine(output, "submissions-backup.db");
        store.Backup(backup);
        Require(store.DeleteSubmissions(rows) == 2 && store.HasDeletedSubmissions() && store.LoadSubmissions().Count == 0 &&
            new WorkStore(path).UndoSubmissionDeletion() == 2, "batch deletion and undo survive reopening");
        store.DeleteSubmissions(rows);
        store.Restore(backup);
        Require(store.LoadSubmissions().SequenceEqual(rows), "backup restores both submissions");

        var window = new MainWindow(store, verification: true) { WindowState = WindowState.Normal, Width = 1200, Height = 780 };
        window.Show();
        window.SubmissionsNav.IsChecked = true;
        window.UpdateLayout();
        Require(window.SubmissionsPage.IsVisible && !window.PetitionsPage.IsVisible && !window.Filters.IsVisible &&
            window.SubmissionGrid.Items.Count == 2 && window.NewButton.IsVisible, "register opens independently");
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        CaptureWindow(window, Path.Combine(output, "submissions.png"));
        VerifySelectionCheckboxes(window.SubmissionGrid, window.SubmissionSelectAllBox, window.SubmissionSelectionSummary, () =>
        {
            window.SubmissionSearch.Text = " ";
            window.SubmissionSearch.Clear();
        });
        window.SubmissionSearch.Text = "du toan";
        PickFilter(window.SubmissionAgencyFilter, sample.Agency);
        PickFilter(window.SubmissionStatusFilter, sample.Status);
        var report = window.CreateStatisticsReport(ReportKind.Submissions, null);
        Require(report.Entries.Single().Title == sample.Content && report.Entries.Single().Details.Length == 4 &&
            window.CreateStatisticsReport(ReportKind.Submissions, new(DateField.Issued, DatePeriod.Day, day, day)).Entries.Length == 1,
            "search without diacritics, filters, meeting outcomes and issued date reports");
        StatisticsReportExport.Save(Path.Combine(output, "submissions.pdf"), report, false);
        StatisticsReportExport.Save(Path.Combine(output, "submissions.docx"), report, true);
        window.SubmissionSearch.Clear();
        window.SubmissionAgencyFilter.SelectedIndex = window.SubmissionStatusFilter.SelectedIndex = 0;
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var editor = window.OwnedWindows.OfType<SubmissionEditor>().Single();
            Require(editor.NumberBox.Text == "3", "next STT is suggested");
            foreach (var (button, box, oldName, newName, extra, removed) in new[]
            {
                (editor.EditAgenciesButton, editor.AgencyBox, sample.Agency, "Văn phòng Đảng ủy", "HĐND xã", rows[1].Agency),
                (editor.EditStatusesButton, editor.StatusBox, sample.Status, "Đã thông qua", "Chờ ký", rows[1].Status)
            })
            {
                Require(button.IsVisible && box.Items.Contains(oldName), "existing submission values are editable suggestions");
                box.SelectedItem = oldName;
                editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var dialog = editor.OwnedWindows.OfType<SelectionOptionsDialog>().Single();
                    dialog.NewOption.Text = extra;
                    dialog.AddButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.Choices.SelectedItem = oldName;
                    if (box == editor.StatusBox)
                        CaptureWindow(dialog, Path.Combine(output, "submission-options.png"));
                    dialog.NewOption.Text = newName;
                    dialog.RenameButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.Choices.SelectedItem = removed;
                    dialog.RemoveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(box.Text == newName && box.Items.Contains(extra) && !box.Items.Contains(oldName) && !box.Items.Contains(removed),
                    "saving suggestions updates the current choice and hides removed values");
            }
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(editor.ValidationText.Text.Length > 0, "content is required");
            editor.ContentBox.Text = "Kế hoạch kiểm tra";
            editor.IssuedBox.Text = "31/02/2026";
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(editor.ValidationText.Text.Contains("ngày ban hành"), "invalid dates are rejected");
            editor.IssuedBox.Text = "11/12/2026";
            editor.AgencyBox.Text = "Ủy ban Kiểm tra";
            editor.StatusBox.Text = "Đang xem xét";
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        window.NewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(store.LoadSubmissions().Single(row => row.Number == "3").Status == "Đang xem xét", "editor saves a new submission");
        window.SubmissionGrid.SelectedIndex = 0;
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var editor = window.OwnedWindows.OfType<SubmissionEditor>().Single();
            Require(editor.AgencyBox.Text == sample.Agency && editor.StatusBox.Text == sample.Status &&
                editor.AgencyBox.Items.Contains("HĐND xã") && !editor.AgencyBox.Items.Contains(rows[1].Agency) &&
                editor.StatusBox.Items.Contains("Chờ ký") && !editor.StatusBox.Items.Contains(rows[1].Status) &&
                !editor.StatusBox.Items.Contains("HĐND xã") && !editor.AgencyBox.Items.Contains("Chờ ký"),
                "independent lists persist without changing existing records");
            CaptureWindow(editor, Path.Combine(output, "submission-editor.png"));
            var app = (App)Application.Current;
            app.ApplyDarkMode(true);
            editor.Width = editor.MinWidth;
            editor.Height = editor.MinHeight;
            editor.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            CaptureWindow(editor, Path.Combine(output, "submission-editor-small-dark.png"));
            app.ApplyDarkMode(false);
            editor.StandingCommitteeBox.Text = "Đã bổ sung dự toán";
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        window.SubmissionOpenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(store.LoadSubmissions()[0] == rows[0] with { StandingCommitteeResult = "Đã bổ sung dự toán" }, "editing one result preserves the others");
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = window.OwnedWindows.OfType<DateFilterDialog>().Single();
            Require(dialog.FieldBox.Items.Count == 1, "submission dates are limited to the issue date");
            dialog.PeriodBox.SelectedIndex = (int)DatePeriod.Day;
            dialog.StartBox.SelectedDate = day.ToDateTime(TimeOnly.MinValue);
            dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        window.SubmissionDatesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(window.SubmissionGrid.Items.Count == 1 && window.SubmissionDateSummary.IsVisible, "date filter limits the grid");
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = window.OwnedWindows.OfType<ReportExportDialog>().Single();
            Require(dialog.Report?.ItemLabel == "nội dung trình" && dialog.Report.Entries.Length == 1, "report uses the filtered register");
            dialog.Close();
        }));
        window.ReportButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SubmissionWorkbook.Export(excel, store.LoadSubmissions());
        Require(store.ImportSubmissions(SubmissionWorkbook.Read(excel)) == 0, "exporting manual and edited items and importing them does not duplicate them");
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        CaptureWindow(window, Path.Combine(output, "submissions-small.png"));
        window.Close();
    }
}
