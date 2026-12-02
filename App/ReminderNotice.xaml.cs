using System;
using System.Windows;
using System.Windows.Input;

namespace DangUy;

public partial class ReminderNotice : Window
{
    private readonly Action showAgenda;

    internal bool IsPreview { get; }

    internal ReminderNotice(bool preview, ReminderCounts tasks, ReminderCounts petitions, Action showAgenda)
    {
        this.showAgenda = showAgenda;
        IsPreview = preview;
        InitializeComponent();
        if (preview) Title = NoticeHeading.Text = "Thông báo thử";
        UpdateCounts(tasks, petitions);
        SizeChanged += (_, _) => PlaceOnDesktop();
        PlaceOnDesktop();
    }

    internal void UpdateCounts(ReminderCounts tasks, ReminderCounts petitions)
    {
        TaskSummary.Text = tasks.Total == 0 ? "Không có nhiệm vụ cần nhắc" : tasks.Summary;
        PetitionSummary.Text = petitions.Total == 0 ? "Không có đơn thư cần nhắc" : petitions.Summary;
    }

    private void PlaceOnDesktop()
    {
        const int margin = 16;
        var desktop = SystemParameters.WorkArea;
        Left = Math.Max(desktop.Left, desktop.Right - Width - margin);
        Top = Math.Max(desktop.Top, desktop.Bottom - ActualHeight - margin);
    }

    private void DismissClicked(object sender, RoutedEventArgs e) => Close();

    private void OpenClicked(object sender, RoutedEventArgs e)
    {
        Close();
        showAgenda();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
