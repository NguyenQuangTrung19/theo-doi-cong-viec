using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DangUy;

public partial class MainWindow
{
    private sealed record SubmissionLine(Submission Item) : ICheckableRow
    {
        public string Id => Item.Id;
        public RowCheck Check { get; } = new();
        public int NumberSort => int.TryParse(Item.Number, out var number) ? number : int.MaxValue;
    }

    private IReadOnlyList<Submission> submissions = [];
    private DateFilter? submissionDates;
    private string? SelectedAgency => (SubmissionAgencyFilter.SelectedItem as Choice<string?>)?.Value;
    private string? SelectedSubmissionStatus => (SubmissionStatusFilter.SelectedItem as Choice<string?>)?.Value;

    private void LoadSubmissions(string message = "", string? selectedId = null)
    {
        submissions = store.LoadSubmissions();
        UndoSubmissionDeleteButton.Visibility = VisibleIf(IsAdmin && store.HasDeletedSubmissions());
        var wasUpdating = updating;
        updating = true;
        PopulateLabelFilter(SubmissionAgencyFilter, "Tất cả cơ quan trình", [], submissions.Select(item => item.Agency));
        PopulateLabelFilter(SubmissionStatusFilter, "Mọi trạng thái", [], submissions.Select(item => item.Status));
        updating = wasUpdating;
        SubmissionSummary.Text = $"{submissions.Count} nội dung trình · {submissions.Count(HasResult)} đã có kết quả họp";
        RefreshSubmissionGrid(selectedId);
        SubmissionFooter.Text = message;
    }

    private static bool HasResult(Submission item) =>
        item.StandingResult.Length + item.StandingCommitteeResult.Length + item.ExecutiveCommitteeResult.Length > 0;

    private void RefreshSubmissionGrid(string? selectedId = null)
    {
        var agency = SelectedAgency;
        var status = SelectedSubmissionStatus;
        var terms = WorkItem.SearchKey(SubmissionSearch.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var rows = submissions.Where(item =>
            (submissionDates is null || submissionDates.Matches(item.Issued)) &&
            (agency is null || SelectionCatalog.Equality.Equals(agency, item.Agency)) &&
            (status is null || SelectionCatalog.Equality.Equals(status, item.Status)) &&
            (terms.Length == 0 || terms.All(item.SearchText.Contains)))
            .Select(item => new SubmissionLine(item)).OrderBy(row => row.NumberSort).ThenBy(row => row.Item.Number).ToArray();
        RefreshGridRows(SubmissionGrid, rows, selectedId, SubmissionChecksChanged);
        UpdateSubmissionSelection();
        SubmissionGridTotal.Text = $"{rows.Length} / {submissions.Count} nội dung trình";
        SubmissionEmpty.Text = rows.Length > 0 ? "" : submissions.Count > 0 ? "Không có nội dung trình phù hợp với bộ lọc." :
            IsAdmin ? "Chọn Thêm nội dung trình hoặc Nhập Excel để bắt đầu." : "Chưa có nội dung trình.";
        if (selectedId is not null && SubmissionGrid.SelectedItem is { } selected) SubmissionGrid.ScrollIntoView(selected);
    }

    private void SubmissionFilterChanged(object sender, RoutedEventArgs e)
    {
        if (SubmissionSearchHint is not null) SubmissionSearchHint.Visibility = VisibleIf(SubmissionSearch.Text.Length == 0);
        if (!updating && SubmissionGrid is not null) RefreshSubmissionGrid();
    }

    private void ShowSubmissions(object sender, RoutedEventArgs e)
    {
        ClearSubmissionFilters(sender, e);
        SubmissionsNav.IsChecked = true;
    }

    private void ClearSubmissionFilters(object sender, RoutedEventArgs e)
    {
        updating = true;
        SubmissionSearch.Clear();
        SubmissionAgencyFilter.SelectedIndex = SubmissionStatusFilter.SelectedIndex = 0;
        updating = false;
        SetSubmissionDates(null);
    }

    private void EditSubmissionDates(object sender, RoutedEventArgs e)
    {
        var dialog = new DateFilterDialog(false, submissionDates, issuedOnly: true) { Owner = this };
        if (dialog.ShowDialog() == true) SetSubmissionDates(dialog.Result);
    }

    private void SetSubmissionDates(DateFilter? filter)
    {
        submissionDates = filter;
        ShowDateFilter(SubmissionDatesButton, SubmissionDateSummary, filter?.Label(false));
        RefreshSubmissionGrid();
    }

    private void SubmissionSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSubmissionSelection();

    private void SubmissionChecksChanged(object? sender, PropertyChangedEventArgs e) => ChecksChanged(SubmissionGrid, UpdateSubmissionSelection);

    private void UpdateSubmissionSelection() =>
        UpdateSelectionActions(SubmissionGrid, SubmissionOpenButton, SubmissionDeleteButton, SubmissionSelectionSummary, SubmissionSelectAllBox);

    private void ToggleSubmissionSelection(object sender, RoutedEventArgs e) => ToggleVisibleChecks(SubmissionGrid, UpdateSubmissionSelection);

    private void OpenSelectedSubmission(object sender, RoutedEventArgs e)
    {
        if (RowToOpen(SubmissionGrid) is SubmissionLine row) EditSubmission(row.Item);
    }

    private void SubmissionDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DetailRow(SubmissionGrid, e) is { Item: SubmissionLine row }) EditSubmission(row.Item);
    }

    private void SubmissionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RowToOpen(SubmissionGrid) is not SubmissionLine row) return;
        e.Handled = true;
        EditSubmission(row.Item);
    }

    private void EditSubmission(Submission? item)
    {
        if (item is null && !IsAdmin) return;
        var editor = new SubmissionEditor(item, submissions, new SelectionCatalog(store),
            item is null || !IsAdmin ? null : owner => DeleteSubmissions([item], owner),
            IsAdmin ? saved => Task.Run(() => store.SaveSubmission(saved, item)) : null) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result is not { } saved) return;
        try
        {
            LoadSubmissions(item is null ? "Đã thêm nội dung trình." : "Đã lưu thay đổi.", saved.Id);
            if (SubmissionGrid.SelectedItem is null) SubmissionFooter.Text += " Mục vừa lưu nằm ngoài bộ lọc hiện tại.";
        }
        catch (Exception error) { ReportFailure("Cập nhật danh sách nội dung trình", error); }
    }

    private void DeleteSelectedSubmission(object sender, RoutedEventArgs e) =>
        DeleteSubmissions(DeletionRows<SubmissionLine>(SubmissionGrid).Select(row => row.Item).ToArray(), this);

    private bool DeleteSubmissions(IReadOnlyList<Submission> selected, Window owner)
    {
        if (!IsAdmin || selected.Count == 0) return false;
        const string action = "Xóa nội dung trình";
        var confirmed = selected.Count == 1
            ? ConfirmDeletion(owner, action, selected[0].Content, selected[0].Code, "Các kết quả họp đi kèm cũng sẽ bị xóa.")
            : ConfirmDeletion(owner, action, $"Xóa {selected.Count} nội dung trình đã chọn và các kết quả họp đi kèm?");
        if (!confirmed) return false;
        int deleted;
        try { deleted = store.DeleteSubmissions(selected); }
        catch (Exception error) { ReportFailure(action, error, owner); return false; }
        try { LoadSubmissions($"Đã xóa {deleted} nội dung trình."); }
        catch (Exception error) { ReportFailure("Cập nhật danh sách nội dung trình", error, owner); }
        return true;
    }

    private void UndoSubmissionDeletion(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        try
        {
            LoadSubmissions($"Đã khôi phục {store.UndoSubmissionDeletion()} nội dung trình.");
            ShowPageMessage(SubmissionFooter.Text);
        }
        catch (Exception error) { ReportFailure("Hoàn tác xóa nội dung trình", error); }
    }

    private async void ImportSubmissions(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        var dialog = new OpenFileDialog { Filter = "Bảng tính Excel (*.xlsx)|*.xlsx", Title = "Chọn bảng nội dung trình" };
        if (dialog.ShowDialog(this) != true) return;
        importsInProgress++;
        SubmissionImportButton.IsEnabled = false;
        SubmissionFooter.Text = "Đang nhập nội dung trình…";
        try
        {
            var target = store;
            var incoming = await Task.Run(() => SubmissionWorkbook.Read(dialog.FileName));
            var count = await Task.Run(() => target.ImportSubmissions(incoming));
            LoadSubmissions($"Đã nhập {count} nội dung trình. Bỏ qua {incoming.Length - count} dòng trùng.");
        }
        catch (Exception error)
        {
            SubmissionFooter.Text = "Nhập Excel chưa thành công.";
            ReportFailure("Nhập nội dung trình", error);
        }
        finally { SubmissionImportButton.IsEnabled = true; importsInProgress--; }
    }

    private async void ExportSubmissions(object sender, RoutedEventArgs e)
    {
        var rows = SubmissionGrid.Items.Cast<SubmissionLine>().Select(row => row.Item).ToArray();
        var dialog = new SaveFileDialog { Filter = "Bảng tính Excel (*.xlsx)|*.xlsx", FileName = $"Noi-dung-trinh-{today:yyyy-MM-dd}.xlsx" };
        if (dialog.ShowDialog(this) != true) return;
        SubmissionExportButton.IsEnabled = false;
        try
        {
            await Task.Run(() => SubmissionWorkbook.Export(dialog.FileName, rows));
            SubmissionFooter.Text = rows.Length == 0 ? "Đã lưu mẫu Excel trống." : $"Đã xuất {rows.Length} nội dung trình.";
        }
        catch (Exception error) { ReportFailure("Xuất nội dung trình", error); }
        finally { SubmissionExportButton.IsEnabled = true; }
    }
}
