using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DangUy;

public partial class PetitionEditor : Window
{
    private readonly Petition original;
    private readonly List<PetitionStep> steps;
    private readonly SelectionCatalog catalog;
    private readonly IReadOnlyList<Petition> choices;
    private int activeStep = -1;
    private bool updatingSteps;

    internal Petition? Result { get; private set; }

    internal PetitionEditor(Petition? petition, IReadOnlyList<Petition> choices, SelectionCatalog catalog)
    {
        this.catalog = catalog;
        this.choices = choices;
        original = petition ?? new Petition();
        steps = original.Steps.ToList();
        if (steps.Count == 0) steps.Add(new PetitionStep());

        InitializeComponent();
        Title = Heading.Text = petition is null ? "Thêm hồ sơ đơn thư" : "Chi tiết hồ sơ đơn thư";
        SourceText.Text = original.SourceLabel;
        NumberBox.Text = original.Number;
        ReceivedBox.Text = original.ReceivedText;
        SenderBox.Text = original.Sender;
        ContentBox.Text = original.Content;
        catalog.Populate(SelectionList.PetitionCategory, CategoryBox, CategorySuggestions, original.Category);
        catalog.Populate(SelectionList.PetitionProgress, ProgressBox, ProgressSuggestions, "");
        RebuildSteps(0);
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
        RemoveStepButton.IsEnabled = steps.Count > 1;
        updatingSteps = false;
        DisplayStep(selected);
    }

    private void DisplayStep(int index)
    {
        activeStep = index;
        var step = steps[index];
        AcceptedBox.Text = step.Accepted;
        ReturnedBox.Text = step.Returned;
        ReferredBox.Text = step.Referred;
        DeadlineBox.Text = step.DeadlineText;
        NoteBox.Text = step.Note;
        ProgressBox.Text = step.Progress;
    }

    private void CaptureStep()
    {
        if (activeStep < 0) return;
        steps[activeStep] = new PetitionStep
        {
            Accepted = AcceptedBox.Text.Trim(),
            Returned = ReturnedBox.Text.Trim(),
            Referred = ReferredBox.Text.Trim(),
            DeadlineText = DeadlineBox.Text.Trim(),
            Note = NoteBox.Text.Trim(),
            Progress = ProgressBox.Text.Trim()
        };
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
        steps.Add(new PetitionStep());
        RebuildSteps(steps.Count - 1);
    }

    private void RemoveStep(object sender, RoutedEventArgs e)
    {
        steps.RemoveAt(activeStep);
        RebuildSteps(System.Math.Min(activeStep, steps.Count - 1));
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        var content = ContentBox.Text.Trim();
        if (content.Length == 0)
        {
            ValidationText.Text = "Nhập nội dung vụ việc để lưu hồ sơ.";
            ContentBox.Focus();
            return;
        }
        CaptureStep();
        var savedSteps = steps.Where(step => step.HasDetails).ToArray();
        Result = original with
        {
            Number = NumberBox.Text.Trim(), ReceivedText = ReceivedBox.Text.Trim(), Sender = SenderBox.Text.Trim(),
            Content = content, Category = CategoryBox.Text.Trim(),
            Steps = savedSteps.Length == 0 ? new[] { new PetitionStep() } : savedSteps
        };
        DialogResult = true;
    }
}
