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
    private sealed record OriginChoice(WorkOrigin Value, string Label);
    private readonly WorkItem draft;
    private readonly IReadOnlyList<WorkItem> choices;
    private readonly SelectionCatalog catalog;
    private readonly Func<Window, bool>? delete;
    private readonly Func<WorkItem, Task>? persist;
    private bool saving;
    private bool initializing = true;
    internal WorkItem? Result { get; private set; }

    internal WorkEditor(WorkItem? item, WorkScope scope, WorkOrigin origin, IReadOnlyList<WorkItem> related, IReadOnlyList<string> history,
        IReadOnlyList<WorkItem> choices, SelectionCatalog catalog, Func<Window, bool>? delete = null, Func<WorkItem, Task>? persist = null)
    {
        this.choices = choices;
        this.catalog = catalog;
        this.delete = delete;
        this.persist = persist;
        draft = item ?? new WorkItem { Scope = scope, Origin = origin, Issued = WorkItem.Today };
        InitializeComponent();
        DeleteButton.Visibility = delete is null ? Visibility.Collapsed : Visibility.Visible;
        Title = EditorHeading.Text = item is null ? "Thêm nhiệm vụ" : "Chi tiết nhiệm vụ";
        SourceText.Text = draft.SourceLabel;
        TitleBox.Text = draft.Title;
        CodeBox.Text = draft.Code;
        IssuedBox.Text = WorkItem.Format(draft.Issued);
        catalog.Populate(SelectionList.WorkCategory, CategoryBox, CategorySuggestions, draft.Category);
        ScopeBox.SelectedIndex = (int)draft.Scope;
        OriginBox.ItemsSource = Enum.GetValues<WorkOrigin>().Select(value => new OriginChoice(value, WorkItem.OriginName(value))).ToArray();
        OriginBox.SelectedValue = draft.Origin;
        PopulateOwners(draft.Owners);
        DueBox.Text = WorkItem.Format(draft.Due);
        DueNoteBox.Text = draft.DueNote;
        DoneBox.Text = WorkItem.Format(draft.Completed);
        DoneNoteBox.Text = draft.CompletionNote;
        DoneNotePanel.Visibility = draft.CompletionNote.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        StateBox.SelectedIndex = (int)draft.State;
        ResultBox.Text = draft.Result;
        DescriptionBox.Text = draft.Description;
        if (draft.HasCompletionIssue(WorkItem.Today)) ValidationText.Text = "Ngày hoàn thành đang ở tương lai hoặc trước ngày ban hành. Hãy đối chiếu Excel.";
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
        if (item is null) Loaded += (_, _) => TitleBox.Focus();
    }

    private IEnumerable<string> CategorySuggestions => choices.Select(row => row.Category);
    private IEnumerable<string> OwnerSuggestions => choices.Where(item => (int)item.Scope == ScopeBox.SelectedIndex).SelectMany(item => WorkItem.SplitOwners(item.Owners));
    private SelectionList OwnerList => ScopeBox.SelectedIndex == (int)WorkScope.Unit ? SelectionList.UnitOwner : SelectionList.OfficeOwner;

    private void PopulateOwners(string current) => catalog.Populate(OwnerList, OwnersBox, OwnerSuggestions, current);

    private void EditCategories(object sender, RoutedEventArgs e) => catalog.Edit(this, "Nhóm công việc", SelectionList.WorkCategory, CategoryBox, CategorySuggestions);

    private void EditOwners(object sender, RoutedEventArgs e) => catalog.Edit(this, "Danh sách phụ trách", OwnerList, OwnersBox, OwnerSuggestions);

    private void ScopeChanged(object sender, SelectionChangedEventArgs e) { if (!initializing) PopulateOwners(OwnersBox.Text); }

    private void CompleteToday(object sender, RoutedEventArgs e)
    {
        DoneBox.Text = WorkItem.Format(WorkItem.Today);
        StateBox.SelectedIndex = (int)WorkState.Active;
    }

    private void Delete(object sender, RoutedEventArgs e)
    {
        if (delete?.Invoke(this) == true) DialogResult = false;
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) { Invalid(TitleBox, "Nhập nội dung công việc."); return; }
        if (!ReadDate(IssuedBox, "Ngày ban hành", out var issued) || !ReadDate(DueBox, "Hạn hoàn thành", out var due) || !ReadDate(DoneBox, "Ngày hoàn thành", out var done)) return;
        if ((done != draft.Completed || issued != draft.Issued) && (done > WorkItem.Today || done < issued))
        {
            Invalid(DoneBox, "Ngày hoàn thành phải từ ngày ban hành đến hôm nay.");
            return;
        }
        var result = draft with
        {
            Scope = (WorkScope)ScopeBox.SelectedIndex, Origin = OriginBox.SelectedValue is WorkOrigin origin ? origin : WorkOrigin.Unassigned,
            Title = TitleBox.Text.Trim(), Code = CodeBox.Text.Trim(), Issued = issued, Category = CategoryBox.Text.Trim(),
            Owners = string.Join(" + ", WorkItem.SplitOwners(OwnersBox.Text).Distinct(StringComparer.OrdinalIgnoreCase)),
            Due = due, DueNote = DueNoteBox.Text.Trim(), Completed = done, CompletionNote = done.HasValue && done != draft.Completed ? "" : DoneNoteBox.Text.Trim(),
            State = (WorkState)StateBox.SelectedIndex, Result = ResultBox.Text.Trim(), Description = DescriptionBox.Text.Trim()
        };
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

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (saving) e.Cancel = true;
        base.OnClosing(e);
    }

    private bool ReadDate(TextBox textBox, string label, out DateOnly? day)
    {
        day = null;
        var value = textBox.Text.Trim();
        if (value.Length == 0) return true;
        if (DateOnly.TryParseExact(value, new[] { "d/M/yyyy", "d-M-yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            day = date;
            return true;
        }
        Invalid(textBox, $"{label} cần có dạng dd/mm/yyyy.");
        return false;
    }

    private void Invalid(TextBox field, string message)
    {
        ValidationText.Text = message;
        field.Focus();
    }
}
