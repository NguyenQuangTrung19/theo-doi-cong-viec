using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DangUy;

public partial class MainWindow
{
    private static readonly Choice<PetitionFilter>[] PetitionFilters =
    {
        new(PetitionFilter.All, "Tất cả hồ sơ"), new(PetitionFilter.Completed, "Hoàn thành"),
        new(PetitionFilter.Open, "Đang xử lý"), new(PetitionFilter.Soon, "Sắp đến hạn"),
        new(PetitionFilter.Overdue, "Quá hạn")
    };

    private static readonly Choice<PetitionFilter>[] PetitionStatusFilters =
    [
        .. PetitionFilters,
        new(PetitionFilter.CompletedOnTime, "Hoàn thành đúng hạn"), new(PetitionFilter.CompletedLate, "Hoàn thành trễ")
    ];

    private sealed record PetitionMetric(PetitionFilter Filter, string Label, int Count, Brush Accent)
    {
        public string Tooltip => Filter == PetitionFilter.Soon
            ? $"Mở {Count} hồ sơ có hạn xử lý trong 7 ngày tới, tính cả hôm nay"
            : $"Mở danh sách {Label.ToLowerInvariant()} ({Count})";
    }

    private sealed record PetitionLine(Petition Item, bool Completed, DateOnly? Deadline, PetitionFilter Filter, int? CompletionDelay) : ICheckableRow
    {
        public string Id => Item.Id;
        public RowCheck Check { get; } = new();
        public string Due => WorkItem.Format(Deadline);
        public string Completion => WorkItem.Format(Item.CompletedOn);
        public string Received => Item.ReceivedText;
        public string Status => Completed ? PetitionStep.CompletionLabel(CompletionDelay) : PetitionFilters.First(choice => choice.Value == Filter).Label;
        public Brush Accent => CompletionDelay > 0 ? OverdueColors.Accent : PetitionAccent(Filter);
        public int NumberSort => int.TryParse(Item.Number, out var number) ? number : int.MaxValue;
    }

    private IReadOnlyList<Petition> petitions = Array.Empty<Petition>();
    private PetitionLine[] petitionRows = Array.Empty<PetitionLine>();
    private string? SelectedPetitionCategory => (PetitionCategoryFilter.SelectedItem as Choice<string?>)?.Value;

    private void LoadPetitions(string? message = null, string? selectedId = null)
    {
        UndoPetitionDeleteButton.Visibility = VisibleIf(IsAdmin && store.HasDeletedPetitions());
        petitions = store.LoadPetitions();
        var wasUpdating = updating;
        updating = true;
        PopulateLabelFilter(PetitionCategoryFilter, "Tất cả phân loại", [], petitions.Select(item => item.Category));
        var progress = FilterLabels(petitions.SelectMany(item => item.Steps).Select(step => step.Progress))
            .Except(PetitionStatusFilters.Select(choice => choice.Label), SelectionCatalog.Equality)
            .Select(label => new Choice<PetitionFilter>(PetitionFilter.CustomProgress, label));
        PopulateStatusFilter(PetitionStatusBox, PetitionStatusFilters.Concat(progress).ToArray());
        updating = wasUpdating;
        RefreshPetitions(selectedId);
        RefreshReminderAgenda();
        PetitionFooter.Text = message ?? (petitions.Count == 0
            ? "Dùng Nhập Excel để mở bảng theo dõi đơn thư, hoặc thêm hồ sơ mới."
            : "");
    }

    private void RefreshPetitions(string? selectedId = null)
    {
        petitionRows = PetitionRowsForDates(petitionDates).ToArray();
        PetitionMetrics.ItemsSource = PetitionFilters.Select(choice => new PetitionMetric(choice.Value,
            choice.Value == PetitionFilter.All ? "Tổng số hồ sơ" : choice.Label,
            petitionRows.Count(row => Petition.Matches(choice.Value, row.Completed, row.Deadline, today)),
            PetitionAccent(choice.Value))).ToArray();
        RefreshPetitionGrid(selectedId);
    }

    private IEnumerable<PetitionLine> PetitionRowsForDates(DateFilter? filter)
    {
        foreach (var item in petitions)
        {
            var deadline = item.Deadline;
            if (filter is not null && !filter.Matches(filter.Field switch
            {
                DateField.Received => item.Received,
                DateField.Completed => item.CompletedOn,
                _ => deadline
            })) continue;
            var completed = item.IsCompleted;
            yield return new PetitionLine(item, completed, deadline, PetitionStatus(completed, deadline), item.CompletionDelay());
        }
    }

    private static Brush PetitionAccent(PetitionFilter status) => status switch
    {
        PetitionFilter.Completed => CompletedColors.Accent,
        PetitionFilter.Soon => UrgentColors.Accent,
        PetitionFilter.Overdue => OverdueColors.Accent,
        PetitionFilter.Open => ActiveChartColor,
        _ => DefaultColors.Accent
    };

    private PetitionFilter PetitionStatus(bool completed, DateOnly? deadline)
    {
        if (completed) return PetitionFilter.Completed;
        if (Petition.Matches(PetitionFilter.Overdue, completed, deadline, today)) return PetitionFilter.Overdue;
        if (Petition.Matches(PetitionFilter.Soon, completed, deadline, today)) return PetitionFilter.Soon;
        return PetitionFilter.Open;
    }

    private void RefreshPetitionGrid(string? selectedId = null)
    {
        var result = FilteredPetitionRows().ToArray();
        RefreshGridRows(PetitionGrid, result, selectedId, PetitionChecksChanged);
        UpdatePetitionSelection();
        PetitionGridTotal.Text = $"{result.Length} / {petitions.Count} hồ sơ";
    }

    private IEnumerable<PetitionLine> FilteredPetitionRows()
    {
        var status = PetitionStatusBox.SelectedItem as Choice<PetitionFilter>;
        var filter = status?.Value ?? PetitionFilter.All;
        var category = SelectedPetitionCategory;
        var terms = WorkItem.SearchKey(PetitionSearch.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return SortPetitionRows(petitionRows.Where(row =>
            (category is null || SelectionCatalog.Equality.Equals(row.Item.Category.Trim(), category)) &&
            (terms.Length == 0 || PetitionSearchMatches(row.Item, terms)) && (filter switch
            {
                PetitionFilter.CompletedOnTime => row.CompletionDelay == 0,
                PetitionFilter.CompletedLate => row.CompletionDelay > 0,
                PetitionFilter.CustomProgress => row.Item.Steps.Any(step => SelectionCatalog.Equality.Equals(step.Progress.Trim(), status!.Label)),
                _ => Petition.Matches(filter, row.Completed, row.Deadline, today)
            })));
    }

    private static IOrderedEnumerable<PetitionLine> SortPetitionRows(IEnumerable<PetitionLine> source) =>
        source.OrderBy(row => row.Completed).ThenBy(row => row.Deadline ?? DateOnly.MaxValue)
            .ThenByDescending(row => row.Item.Received).ThenBy(row => row.NumberSort);

    private static bool PetitionSearchMatches(Petition item, string[] terms)
    {
        var fields = WorkItem.SearchKey($"{item.Number} {item.ReceivedText} {item.Sender} {item.Content} {item.Category}");
        return terms.All(term => fields.Contains(term, StringComparison.Ordinal));
    }

    private void PetitionFilterChanged(object sender, RoutedEventArgs e)
    {
        if (PetitionSearchHint is not null) PetitionSearchHint.Visibility = VisibleIf(PetitionSearch.Text.Length == 0);
        if (!updating && PetitionGrid is not null) RefreshPetitionGrid();
    }

    private void OpenPetitionMetric(object sender, RoutedEventArgs e)
    {
        var tag = ((Button)sender).Tag;
        var filter = tag is PetitionFilter metric ? metric : Enum.Parse<PetitionFilter>((string)tag);
        ShowPetitions(filter);
    }

    private void ShowPetitions(PetitionFilter filter)
    {
        updating = true;
        PetitionSearch.Clear();
        PetitionCategoryFilter.SelectedIndex = 0;
        PetitionStatusBox.SelectedItem = PetitionFilters.First(choice => choice.Value == filter);
        updating = false;
        PetitionsNav.IsChecked = true;
        RefreshPetitionGrid();
    }

    private void PetitionSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdatePetitionSelection();

    private void PetitionChecksChanged(object? sender, PropertyChangedEventArgs e) => ChecksChanged(PetitionGrid, UpdatePetitionSelection);

    private void UpdatePetitionSelection() =>
        UpdateSelectionActions(PetitionGrid, PetitionOpenButton, PetitionDeleteButton, PetitionSelectionSummary, PetitionSelectAllBox);

    private void TogglePetitionSelection(object sender, RoutedEventArgs e) => ToggleVisibleChecks(PetitionGrid, UpdatePetitionSelection);

    private void OpenSelectedPetition(object sender, RoutedEventArgs e)
    {
        if (RowToOpen(PetitionGrid) is PetitionLine row) EditPetition(row.Item);
    }

    private void DeleteSelectedPetition(object sender, RoutedEventArgs e)
    {
        var selected = DeletionRows<PetitionLine>(PetitionGrid).Select(row => row.Item).ToArray();
        DeletePetitions(selected, this);
    }

    private void PetitionDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DetailRow(PetitionGrid, e) is { Item: PetitionLine row })
            EditPetition(row.Item);
    }

    private void PetitionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RowToOpen(PetitionGrid) is not PetitionLine row) return;
        e.Handled = true;
        EditPetition(row.Item);
    }

    private void EditPetition(Petition? item)
    {
        if (item is null && !IsAdmin) return;
        var editor = new PetitionEditor(item, petitions, new SelectionCatalog(store),
            item is null || !IsAdmin ? null : owner => DeletePetitions([item], owner),
            IsAdmin ? saved => Task.Run(() => store.SavePetition(saved, item)) : null, readOnly: !IsAdmin) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result is not { } saved) return;
        try
        {
            LoadPetitions(item is null ? "Đã thêm hồ sơ." : "Đã lưu thay đổi.", saved.Id);
        }
        catch (Exception error) { ReportFailure("Cập nhật danh sách đơn thư", error); }
    }

    private bool DeletePetitions(IReadOnlyList<Petition> selected, Window owner)
    {
        if (!IsAdmin || selected.Count == 0) return false;
        const string action = "Xóa hồ sơ đơn thư";
        const string consequence = "Các bước xử lý đi kèm cũng sẽ bị xóa.";
        var first = selected[0];
        var reference = first.Number.Length == 0 ? "Hồ sơ chưa có STT" : $"STT {first.Number}";
        if (first.ReceivedText.Length > 0) reference += $" · Ngày nhận {first.ReceivedText}";
        var confirmed = selected.Count == 1
            ? ConfirmDeletion(owner, action, first.Content, reference, consequence)
            : ConfirmDeletion(owner, action, $"Xóa {selected.Count} hồ sơ đơn thư đã chọn?\n\n{consequence}");
        if (!confirmed) return false;

        int deleted;
        try { deleted = store.DeletePetitions(selected); }
        catch (Exception error) { ReportFailure(action, error, owner); return false; }
        try
        {
            LoadPetitions($"Đã xóa {deleted} hồ sơ đơn thư.");
            if (!PetitionsPage.IsVisible) FooterText.Text = PetitionFooter.Text;
        }
        catch (Exception error) { ReportFailure("Cập nhật danh sách đơn thư", error, owner); }
        return true;
    }

    private void UndoPetitionDeletion(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        try
        {
            var restored = store.UndoPetitionDeletion();
            LoadPetitions($"Đã khôi phục {restored} hồ sơ đơn thư.");
            if (!PetitionsPage.IsVisible) FooterText.Text = PetitionFooter.Text;
        }
        catch (Exception error) { ReportFailure("Hoàn tác xóa hồ sơ", error); }
    }

    private async void ImportPetitions(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        var dialog = new OpenFileDialog { Filter = "Bảng tính Excel (*.xlsx)|*.xlsx", Title = "Chọn bảng theo dõi giải quyết đơn thư" };
        if (PetitionWorkbook.FindDefault(AppContext.BaseDirectory) is { } workbook)
        {
            dialog.InitialDirectory = Path.GetDirectoryName(workbook);
            dialog.FileName = Path.GetFileName(workbook);
        }
        if (dialog.ShowDialog(this) != true) return;
        importsInProgress++;
        PetitionImportButton.IsEnabled = false;
        PetitionFooter.Text = "Đang đọc bảng đơn thư…";
        try
        {
            var incoming = await Task.Run(() => PetitionWorkbook.Read(dialog.FileName));
            var target = store;
            var count = await Task.Run(() => target.ImportPetitions(incoming));
            LoadPetitions($"Đã nhập {count} hồ sơ mới. Bỏ qua {incoming.Count - count} hồ sơ đã có.");
        }
        catch (Exception error)
        {
            PetitionFooter.Text = "Nhập Excel chưa thành công.";
            ReportFailure("Nhập bảng đơn thư", error);
        }
        finally { PetitionImportButton.IsEnabled = true; importsInProgress--; }
    }

    internal void VerifyPetitionUi()
    {
        var metrics = PetitionMetrics.Items.Cast<PetitionMetric>().ToArray();
        var completed = petitions.Count(item => item.IsCompleted);
        Verification.Require(metrics[0].Count == petitions.Count && metrics[1].Count == completed &&
            metrics[2].Count == petitions.Count - completed, "petition dashboard counts each dossier once");
        ScopeBox.SelectedIndex = 1;
        Verification.Require(PetitionMetrics.Items.Cast<PetitionMetric>().First().Count == petitions.Count, "task filters do not change petition totals");
        ScopeBox.SelectedIndex = 0;
        var container = (ContentPresenter)PetitionMetrics.ItemContainerGenerator.ContainerFromIndex(1);
        var button = (Button)container.ContentTemplate.FindName("PetitionMetricButton", container);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verification.Require(PetitionsPage.IsVisible && !Filters.IsVisible && PetitionGrid.Items.Count == completed, "petition metric opens completed dossiers");
        ShowPetitions(PetitionFilter.All);
        var sample = petitions[0];
        PetitionSearch.Text = WorkItem.SearchKey(sample.Content);
        Verification.Require(PetitionGrid.Items.Cast<PetitionLine>().Any(row => row.Item.Id == sample.Id), "unaccented petition search");
        PetitionSearch.Clear();
        Verification.Require(PetitionGrid.Items.Count == petitions.Count, "petition grid displays all imported dossiers");
        Verification.VerifySelectionCheckboxes(PetitionGrid, PetitionSelectAllBox, PetitionSelectionSummary, () => RefreshPetitions());
        if (petitions.Select(item => item.Received).FirstOrDefault(date => date.HasValue) is { } received)
        {
            var start = new DateOnly(received.Year, received.Month, 1);
            var end = new DateOnly(received.Year, received.Month, DateTime.DaysInMonth(received.Year, received.Month));
            var filter = new DateFilter(DateField.Received, DatePeriod.Range, start, end);
            var expected = petitions.Count(item => filter.Matches(item.Received));
            SetPetitionDates(filter);
            RefreshPetitions();
            Verification.Require(PetitionGrid.Items.Count == expected && PetitionMetrics.Items.Cast<PetitionMetric>().First().Count == expected &&
                PetitionDateSummary.Text == PetitionDashboardDateSummary.Text && TotalMetric.Text == items.Count.ToString(vietnamese),
                "petition date range applies independently on both screens");
        }
        if (petitions.Select(item => item.Deadline).FirstOrDefault(date => date.HasValue) is { } deadline)
        {
            SetPetitionDates(new DateFilter(DateField.Due, DatePeriod.Day, deadline, deadline));
            RefreshPetitions();
            Verification.Require(PetitionGrid.Items.Count == petitions.Count(item => item.Deadline == deadline), "petition filters by the effective deadline");
        }
        SetPetitionDates(null);
        RefreshPetitions();
        UpdateLayout();
    }

}
