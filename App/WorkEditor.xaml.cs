using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class WorkEditor : Window
{
    private static readonly string[] DateFormats = ["d/M/yyyy", "d-M-yyyy", "yyyy-MM-dd"];
    private readonly WorkItem draft;
    private readonly IReadOnlyList<WorkItem> choices;
    private readonly SelectionCatalog catalog;
    private readonly Func<Window, bool>? delete;
    private readonly Func<WorkItem, Task>? persist;
    private readonly bool progressOnly;
    private bool saving;
    private bool initializing = true;
    internal WorkItem? Result { get; private set; }

    internal WorkEditor(WorkItem? item, string scope, string origin, IReadOnlyList<WorkItem> related, IReadOnlyList<string> history,
        IReadOnlyList<WorkItem> choices, SelectionCatalog catalog, Func<Window, bool>? delete = null, Func<WorkItem, Task>? persist = null,
        bool progressOnly = false, bool readOnly = false)
    {
        this.choices = choices;
        this.catalog = catalog;
        this.delete = delete;
        this.persist = persist;
        this.progressOnly = progressOnly;
        draft = item ?? new WorkItem { Issued = WorkItem.Today };
        InitializeComponent();
        ReadDocumentButton.Visibility = progressOnly || readOnly ? Visibility.Collapsed : Visibility.Visible;
        defaultIssueDate = item is null;
        DeleteButton.Visibility = delete is null ? Visibility.Collapsed : Visibility.Visible;
        Title = EditorHeading.Text = item is null ? "Thêm nhiệm vụ" : "Chi tiết nhiệm vụ";
        SourceText.Text = draft.SourceLabel;
        TitleBox.Text = draft.Title;
        CodeBox.Text = draft.Code;
        IssuedBox.Text = WorkItem.Format(draft.Issued);
        IssuedBox.TextChanged += (_, _) => defaultIssueDate = false;
        catalog.Populate(SelectionList.WorkCategory, CategoryBox, CategorySuggestions, draft.Category);
        catalog.Populate(SelectionList.WorkScope, ScopeBox, ScopeSuggestions, item?.ScopeChoice ?? scope);
        catalog.Populate(SelectionList.WorkOrigin, OriginBox, OriginSuggestions, item?.OriginLabel ?? origin);
        PopulateOwners(draft.Owners);
        DueBox.Text = WorkItem.Format(draft.Due);
        DueNoteBox.Text = draft.DueNote;
        DoneBox.Text = WorkItem.Format(draft.Completed);
        DoneNoteBox.Text = draft.CompletionNote;
        DoneNotePanel.Visibility = draft.CompletionNote.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        catalog.Populate(SelectionList.WorkStatus, StateBox, StatusSuggestions, draft.StateChoice);
        ResultBox.Text = draft.Result;
        DescriptionBox.Text = draft.Description;
        if (progressOnly)
        {
            TitleBox.IsReadOnly = CodeBox.IsReadOnly = IssuedBox.IsReadOnly = DueBox.IsReadOnly = DoneNoteBox.IsReadOnly = true;
            CategoryBox.IsEnabled = ScopeBox.IsEnabled = OriginBox.IsEnabled = OwnersBox.IsEnabled = StateBox.IsEnabled = false;
            EditCategoriesButton.Visibility = EditScopesButton.Visibility = EditOriginsButton.Visibility = EditOwnersButton.Visibility =
                EditStatusesButton.Visibility = Visibility.Collapsed;
        }
        if (readOnly)
        {
            DoneBox.IsReadOnly = DueNoteBox.IsReadOnly = ResultBox.IsReadOnly = DescriptionBox.IsReadOnly = true;
            ConfirmCompletionButton.Visibility = SaveButton.Visibility = Visibility.Collapsed;
        }
        if (draft.HasCompletionIssue) ValidationText.Text = "Ngày hoàn thành đang trước ngày ban hành. Hãy kiểm tra lại hai ngày.";
        if (related.Count > 0)
        {
            RelatedPanel.Visibility = Visibility.Visible;
            RelatedText.Text = string.Join("\n", related.Select(row => $"{row.SourceLabel}  |  {row.Party}  |  {row.DueLabel}"));
        }
        if (history.Count > 0)
        {
            HistoryPanel.Visibility = Visibility.Visible;
            HistoryText.Text = string.Join("\n", history);
        }
        initializing = false;
        UpdateCompletionPreview();
        if (item is null) Loaded += (_, _) => TitleBox.Focus();
    }

    private IEnumerable<string> CategorySuggestions => choices.Select(row => row.Category);
    private IEnumerable<string> ScopeSuggestions => choices.Select(row => row.ScopeChoice);
    private IEnumerable<string> OriginSuggestions => choices.Select(row => row.OriginLabel);
    private IEnumerable<string> StatusSuggestions => choices.Select(row => row.StateChoice);
    private string ScopeSelection => ScopeBox.SelectedItem as string ?? "";
    private string OriginSelection => OriginBox.SelectedItem as string ?? "";
    private string StateSelection => StateBox.SelectedItem as string ?? "";
    private WorkScope CurrentScope => ScopeSelection == draft.ScopeChoice ? draft.Scope :
        ReadChoice(SelectionList.WorkScope, ScopeSelection, WorkItem.ScopeName, WorkScope.Unit);

    private IEnumerable<string> OwnerSuggestions
    {
        get
        {
            var scope = CurrentScope;
            return choices.Where(item => item.Scope == scope).SelectMany(item => WorkItem.SplitOwners(item.Owners));
        }
    }
    private SelectionList OwnerList => CurrentScope == WorkScope.Unit ? SelectionList.UnitOwner : SelectionList.OfficeOwner;

    private void PopulateOwners(string current) => catalog.Populate(OwnerList, OwnersBox, OwnerSuggestions, current);

    private void EditCategories(object sender, RoutedEventArgs e) => catalog.Edit(this, "Nhóm công việc", SelectionList.WorkCategory, CategoryBox, CategorySuggestions);

    private void EditScopes(object sender, RoutedEventArgs e) => catalog.Edit(this, "Phạm vi", SelectionList.WorkScope, ScopeBox, ScopeSuggestions);

    private void EditOrigins(object sender, RoutedEventArgs e) => catalog.Edit(this, "Nhiệm vụ từ", SelectionList.WorkOrigin, OriginBox, OriginSuggestions);

    private void EditOwners(object sender, RoutedEventArgs e) => catalog.Edit(this, "Danh sách phụ trách", OwnerList, OwnersBox, OwnerSuggestions);

    private void EditStatuses(object sender, RoutedEventArgs e) => catalog.Edit(this, "Trạng thái xử lý", SelectionList.WorkStatus, StateBox, StatusSuggestions);

    private void ScopeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initializing && ScopeBox.SelectedItem is string) PopulateOwners(OwnersBox.Text);
    }

    private T ReadChoice<T>(SelectionList list, string label, Func<T, string> labelFor, T fallback) where T : struct, Enum
    {
        var original = catalog.OriginalName(list, label);
        return Enum.GetValues<T>().FirstOrDefault(value => SelectionCatalog.Equality.Equals(labelFor(value), original), fallback);
    }

    private WorkState CurrentState => StateSelection == draft.StateChoice ? draft.State :
        ReadChoice(SelectionList.WorkStatus, StateSelection, WorkItem.StateName, WorkState.Active);

    private static string? CustomChoice(string value, string standard) => value.Length == 0 || value == standard ? null : value;

    private void CompletionDatesChanged(object sender, TextChangedEventArgs e)
    {
        if (!initializing) UpdateCompletionPreview();
    }

    private void UpdateCompletionPreview()
    {
        var validDone = TryReadDate(DoneBox.Text, out var done);
        var validDue = TryReadDate(DueBox.Text, out var due);
        var validIssued = TryReadDate(IssuedBox.Text, out var issued);
        var completion = done ?? WorkItem.Today;
        var lateDays = validDone && validDue && validIssued && WorkItem.IsCompletionDateValid(completion, issued) && due is { } deadline
            ? Math.Max(0, completion.DayNumber - deadline.DayNumber) : 0;
        ConfirmCompletionButton.Content = lateDays > 0 ? "Xác nhận hoàn thành trễ" : "Xác nhận hoàn thành";
        CompletionPreview.Text = done.HasValue ? $"Hoàn thành trễ {lateDays} ngày" : $"Nếu xác nhận hôm nay, nhiệm vụ trễ {lateDays} ngày.";
        CompletionPreview.Visibility = lateDays > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ConfirmCompletion(object sender, RoutedEventArgs e)
    {
        if (!ReadDate(IssuedBox, "Ngày ban hành", out var issued) || !ReadDate(DoneBox, "Ngày hoàn thành", out var done)) return;
        var completed = done ?? WorkItem.Today;
        if (!ValidateCompletion(completed, issued)) return;
        DoneBox.Text = WorkItem.Format(completed);
        if (!progressOnly && CurrentState != WorkState.Active)
            catalog.Populate(SelectionList.WorkStatus, StateBox, StatusSuggestions, WorkItem.StateName(WorkState.Active));
        ValidationText.Text = "";
    }

    private void Delete(object sender, RoutedEventArgs e)
    {
        if (delete?.Invoke(this) == true) DialogResult = false;
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (readingDocument || !ReadDate(DoneBox, "Ngày hoàn thành", out var done)) return;
        var progress = new WorkProgress(draft.Id, done, DueNoteBox.Text.Trim(), ResultBox.Text.Trim(), DescriptionBox.Text.Trim());
        var result = progress.Apply(draft);
        if (progressOnly)
        {
            if (done != draft.Completed && !ValidateCompletion(done, draft.Issued)) return;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(TitleBox.Text)) { Invalid(TitleBox, "Nhập nội dung công việc."); return; }
            if (!ReadDate(IssuedBox, "Ngày ban hành", out var issued) || !ReadDate(DueBox, "Hạn hoàn thành", out var due)) return;
            if ((done != draft.Completed || issued != draft.Issued) && !ValidateCompletion(done, issued)) return;
            result = ReadAdminFields(result, issued, due);
        }
        if (persist is not null)
        {
            saving = true;
            IsEnabled = false;
            ValidationText.Text = "Đang lưu nhiệm vụ…";
            try { await persist(result); }
            catch (Exception error) { ValidationText.Text = error.Message; return; }
            finally { saving = false; IsEnabled = true; }
        }
        Result = result;
        DialogResult = true;
    }

    private WorkItem ReadAdminFields(WorkItem result, DateOnly? issued, DateOnly? due)
    {
        var scope = CurrentScope;
        var origin = OriginSelection == draft.OriginLabel ? draft.Origin :
            ReadChoice(SelectionList.WorkOrigin, OriginSelection, WorkItem.OriginName, WorkOrigin.Unassigned);
        var state = CurrentState;
        var stateLabel = StateSelection;
        var newCompletion = result.Completed.HasValue && result.Completed != draft.Completed;
        if (newCompletion && state != WorkState.Active && stateLabel == draft.StateChoice)
        {
            state = WorkState.Active;
            stateLabel = WorkItem.StateName(state);
        }
        return result with
        {
            Scope = scope, CustomScope = CustomChoice(ScopeSelection, WorkItem.ScopeName(scope)),
            Origin = origin, CustomOrigin = CustomChoice(OriginSelection, WorkItem.OriginName(origin)),
            Title = TitleBox.Text.Trim(), Code = CodeBox.Text.Trim(), Issued = issued, Category = CategoryBox.Text.Trim(),
            Owners = string.Join(" + ", WorkItem.SplitOwners(OwnersBox.Text).Distinct(StringComparer.OrdinalIgnoreCase)),
            Due = due, CompletionNote = newCompletion ? "" : DoneNoteBox.Text.Trim(),
            State = state, CustomStatus = CustomChoice(stateLabel, WorkItem.StateName(state))
        };
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (saving) e.Cancel = true;
        base.OnClosing(e);
    }

    private bool ReadDate(TextBox textBox, string label, out DateOnly? day)
    {
        if (TryReadDate(textBox.Text, out day)) return true;
        Invalid(textBox, $"{label} cần có dạng dd/mm/yyyy.");
        return false;
    }

    private static bool TryReadDate(string text, out DateOnly? day)
    {
        day = null;
        var value = text.Trim();
        if (value.Length == 0) return true;
        if (!DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
        day = date;
        return true;
    }

    private bool ValidateCompletion(DateOnly? completed, DateOnly? issued)
    {
        if (WorkItem.IsCompletionDateValid(completed, issued)) return true;
        Invalid(DoneBox, "Ngày hoàn thành phải từ ngày ban hành trở đi.");
        return false;
    }

    private void Invalid(TextBox field, string message)
    {
        ValidationText.Text = message;
        field.Focus();
    }
}
