using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class PetitionEditor : Window
{
    private readonly Petition original;
    private readonly List<(PetitionStep Step, string CompletedText)> steps;
    private readonly SelectionCatalog catalog;
    private readonly IReadOnlyList<Petition> choices;
    private readonly Func<Window, bool>? delete;
    private readonly Func<Petition, Task>? persist;
    private bool saving;
    private int activeStep = -1;
    private bool updatingSteps;

    internal Petition? Result { get; private set; }

    internal PetitionEditor(Petition? petition, IReadOnlyList<Petition> choices, SelectionCatalog catalog,
        Func<Window, bool>? delete = null, Func<Petition, Task>? persist = null, bool readOnly = false)
    {
        this.catalog = catalog;
        this.choices = choices;
        this.delete = delete;
        this.persist = persist;
        original = petition ?? new Petition();
        steps = original.Steps.Where(step => petition is null || step.HasDetails)
            .Select(step => (step, WorkItem.Format(step.CompletedOn))).ToList();

        InitializeComponent();
        DeleteButton.Visibility = delete is null ? Visibility.Collapsed : Visibility.Visible;
        Title = Heading.Text = petition is null ? "Thêm hồ sơ đơn thư" : "Chi tiết hồ sơ đơn thư";
        SourceText.Text = original.SourceLabel;
        NumberBox.Text = original.Number;
        ReceivedBox.Text = original.ReceivedText;
        SenderBox.Text = original.Sender;
        ContentBox.Text = original.Content;
        catalog.Populate(SelectionList.PetitionCategory, CategoryBox, CategorySuggestions, original.Category);
        catalog.Populate(SelectionList.PetitionProgress, ProgressBox, ProgressSuggestions, "");
        if (readOnly)
        {
            NumberBox.IsReadOnly = ReceivedBox.IsReadOnly = SenderBox.IsReadOnly = ContentBox.IsReadOnly = DeadlineBox.IsReadOnly =
                AcceptedBox.IsReadOnly = ReturnedBox.IsReadOnly = ReferredBox.IsReadOnly = NoteBox.IsReadOnly = CompletedOnBox.IsReadOnly = true;
            CategoryBox.IsEnabled = ProgressBox.IsEnabled = false;
            EditCategoriesButton.Visibility = EditProgressButton.Visibility = AddStepButton.Visibility = RemoveStepButton.Visibility =
                SaveButton.Visibility = Visibility.Collapsed;
        }
        RebuildSteps(steps.Count == 0 ? -1 : 0);
        DeadlineBox.TextChanged += (_, _) => UpdateCompletionPreview();
        CompletedOnBox.TextChanged += (_, _) => UpdateCompletionPreview();
        ReceivedBox.TextChanged += (_, _) => UpdateCompletionPreview();
    }

    private IEnumerable<string> CategorySuggestions => choices.Select(row => row.Category);
    private IEnumerable<string> ProgressSuggestions => choices.SelectMany(row => row.Steps).Select(step => step.Progress);

    private void EditCategories(object sender, RoutedEventArgs e) => catalog.Edit(this, "Phân loại đơn", SelectionList.PetitionCategory, CategoryBox, CategorySuggestions);

    private void EditProgress(object sender, RoutedEventArgs e) => catalog.Edit(this, "Danh sách tiến độ", SelectionList.PetitionProgress, ProgressBox, ProgressSuggestions);

    private void RebuildSteps(int selected)
    {
        updatingSteps = true;
        StepBox.ItemsSource = Enumerable.Range(1, steps.Count).Select(index => $"Bước {index} / {steps.Count}").ToArray();
        StepBox.SelectedIndex = selected;
        StepBox.IsEnabled = RemoveStepButton.IsEnabled = selected >= 0;
        StepFields.Visibility = selected >= 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptySteps.Visibility = selected >= 0 ? Visibility.Collapsed : Visibility.Visible;
        updatingSteps = false;
        DisplayStep(selected);
    }

    private void DisplayStep(int index)
    {
        activeStep = index;
        if (index < 0) return;
        var (step, completedText) = steps[index];
        AcceptedBox.Text = step.Accepted;
        ReturnedBox.Text = step.Returned;
        ReferredBox.Text = step.Referred;
        DeadlineBox.Text = step.DeadlineText;
        CompletedOnBox.Text = completedText;
        NoteBox.Text = step.Note;
        ProgressBox.Text = step.Progress;
        UpdateCompletionPreview();
    }

    private void CaptureStep()
    {
        if (activeStep < 0) return;
        var step = new PetitionStep
        {
            Accepted = AcceptedBox.Text.Trim(),
            Returned = ReturnedBox.Text.Trim(),
            Referred = ReferredBox.Text.Trim(),
            DeadlineText = DeadlineBox.Text.Trim(),
            Note = NoteBox.Text.Trim(),
            Progress = ProgressBox.Text.Trim()
        };
        steps[activeStep] = (step, CompletedOnBox.Text.Trim());
    }

    private void UpdateCompletionPreview()
    {
        var completed = PetitionStep.ParseDate(CompletedOnBox.Text.Trim());
        var received = PetitionStep.ParseDate(ReceivedBox.Text.Trim());
        if (completed is null || !WorkItem.IsCompletionDateValid(completed, received))
        {
            CompletionPreview.Text = "";
            return;
        }

        var step = new PetitionStep { DeadlineText = DeadlineBox.Text, CompletedOn = completed };
        var delay = step.CompletionDelay();
        CompletionPreview.Text = PetitionStep.CompletionLabel(delay);
        CompletionPreview.SetResourceReference(TextBlock.ForegroundProperty, delay > 0 ? "Red" : "CompletedAccent");
    }

    private void StepChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updatingSteps || StepBox.SelectedIndex < 0) return;
        CaptureStep();
        DisplayStep(StepBox.SelectedIndex);
    }

    private void AddStep(object sender, RoutedEventArgs e)
    {
        CaptureStep();
        steps.Add((new PetitionStep(), ""));
        RebuildSteps(steps.Count - 1);
    }

    private void RemoveStep(object sender, RoutedEventArgs e)
    {
        if (activeStep < 0) return;
        steps.RemoveAt(activeStep);
        RebuildSteps(Math.Min(activeStep, steps.Count - 1));
    }

    private void Delete(object sender, RoutedEventArgs e)
    {
        if (delete?.Invoke(this) == true) DialogResult = false;
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        var content = ContentBox.Text.Trim();
        if (content.Length == 0)
        {
            ValidationText.Text = "Nhập nội dung vụ việc để lưu hồ sơ.";
            ContentBox.Focus();
            return;
        }
        CaptureStep();
        var receivedText = ReceivedBox.Text.Trim();
        var received = PetitionStep.ParseDate(receivedText);
        var savedSteps = new List<PetitionStep>();
        for (var index = 0; index < steps.Count; index++)
        {
            var (step, completedText) = steps[index];
            var completed = PetitionStep.ParseDate(completedText);
            var error = completedText.Length > 0 && completed is null ? "Nhập ngày hoàn thành theo dạng dd/mm/yyyy." :
                !WorkItem.IsCompletionDateValid(completed, received) ? "Ngày hoàn thành phải từ ngày nhận đơn trở đi." : null;
            if (error is not null)
            {
                StepBox.SelectedIndex = index;
                ValidationText.Text = error;
                CompletedOnBox.BringIntoView();
                CompletedOnBox.Focus();
                return;
            }
            step = step with { CompletedOn = completed };
            if (step.HasDetails) savedSteps.Add(step);
        }
        var result = original with
        {
            Number = NumberBox.Text.Trim(), ReceivedText = receivedText, Sender = SenderBox.Text.Trim(),
            Content = content, Category = CategoryBox.Text.Trim(),
            Steps = savedSteps.ToArray()
        };
        if (persist is not null)
        {
            saving = true;
            IsEnabled = false;
            ValidationText.Text = "Đang lưu hồ sơ…";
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
}
