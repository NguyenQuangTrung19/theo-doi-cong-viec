using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace DangUy;

public partial class SubmissionEditor : Window
{
    private readonly Submission original;
    private readonly Func<Window, bool>? delete;
    private readonly Func<Submission, Task>? persist;
    private bool saving;
    internal Submission? Result { get; private set; }

    internal SubmissionEditor(Submission? item, IReadOnlyList<Submission> choices, Func<Window, bool>? delete, Func<Submission, Task>? persist)
    {
        this.delete = delete;
        this.persist = persist;
        original = item ?? new Submission { Number = NextNumber(choices) };
        InitializeComponent();
        Title = Heading.Text = item is null ? "Thêm nội dung trình" : "Chi tiết nội dung trình";
        NumberBox.Text = original.Number;
        CodeBox.Text = original.Code;
        IssuedBox.Text = original.IssuedText;
        ContentBox.Text = original.Content;
        AgencyBox.ItemsSource = Suggestions(choices.Select(row => row.Agency));
        AgencyBox.Text = original.Agency;
        StatusBox.ItemsSource = Suggestions(choices.Select(row => row.Status));
        StatusBox.Text = original.Status;
        StandingBox.Text = original.StandingResult;
        StandingCommitteeBox.Text = original.StandingCommitteeResult;
        ExecutiveCommitteeBox.Text = original.ExecutiveCommitteeResult;
        DeleteButton.Visibility = delete is null ? Visibility.Collapsed : Visibility.Visible;
        if (persist is null)
        {
            NumberBox.IsReadOnly = CodeBox.IsReadOnly = IssuedBox.IsReadOnly = ContentBox.IsReadOnly =
                StandingBox.IsReadOnly = StandingCommitteeBox.IsReadOnly = ExecutiveCommitteeBox.IsReadOnly = true;
            AgencyBox.IsEnabled = StatusBox.IsEnabled = false;
            SaveButton.Visibility = Visibility.Collapsed;
        }
    }

    private static string NextNumber(IEnumerable<Submission> items) =>
        (1L + items.Select(row => int.TryParse(row.Number, out var n) ? n : 0).DefaultIfEmpty().Max()).ToString();

    private static string[] Suggestions(IEnumerable<string> values) =>
        values.Where(value => value.Length > 0).Distinct(SelectionCatalog.Equality).Order().ToArray();

    private void Delete(object sender, RoutedEventArgs e)
    {
        if (delete?.Invoke(this) == true) DialogResult = false;
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (persist is null || saving) return;
        var issued = WorkbookData.ParseDate(IssuedBox.Text.Trim());
        if (issued is null && !string.IsNullOrWhiteSpace(IssuedBox.Text))
        {
            ValidationText.Text = "Nhập ngày ban hành theo dạng dd/mm/yyyy.";
            IssuedBox.Focus();
            return;
        }
        if (string.IsNullOrWhiteSpace(ContentBox.Text))
        {
            ValidationText.Text = "Nhập nội dung trình để lưu.";
            ContentBox.Focus();
            return;
        }
        var result = original with
        {
            Number = NumberBox.Text.Trim(), Code = CodeBox.Text.Trim(), Issued = issued,
            Content = ContentBox.Text.Trim(), Agency = AgencyBox.Text.Trim(), Status = StatusBox.Text.Trim(),
            StandingResult = StandingBox.Text.Trim(), StandingCommitteeResult = StandingCommitteeBox.Text.Trim(),
            ExecutiveCommitteeResult = ExecutiveCommitteeBox.Text.Trim()
        };
        saving = true;
        IsEnabled = false;
        ValidationText.Text = "Đang lưu…";
        try { await persist(result); }
        catch (Exception error) { ValidationText.Text = error.Message; return; }
        finally { saving = false; IsEnabled = true; }
        Result = result;
        DialogResult = true;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (saving) e.Cancel = true;
        base.OnClosing(e);
    }
}
