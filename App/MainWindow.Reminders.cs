using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DangUy;

public partial class MainWindow
{
    private const string ReminderAcknowledgedKey = "reminder-acknowledged-date";
    private static readonly (DeadlineState State, string Label)[] ReminderGroups =
    {
        (DeadlineState.Overdue, "Quá hạn"), (DeadlineState.Today, "Đến hạn hôm nay"),
        (DeadlineState.Urgent, "Còn 1–3 ngày"), (DeadlineState.Soon, "Còn 4–7 ngày")
    };

    private ReminderEntry[] reminders = Array.Empty<ReminderEntry>();
    private ReminderNotice? reminderNotice;
    private string? acknowledgedReminderDate;

    private void LoadReminderSettings()
    {
        acknowledgedReminderDate = localStore.GetSetting(ReminderAcknowledgedKey);
        NotificationsBox.IsChecked = localStore.GetSetting("notifications") != "off";
    }

    private void RefreshReminderAgenda()
    {
        reminders = ReminderAgenda.Build(items, petitions, today);
        ReminderCount.Text = reminders.Length.ToString(vietnamese);
        ReminderBadge.Visibility = VisibleIf(reminders.Length > 0);
        RebuildReminderSections();
        if (reminderNotice is not { } notice) return;
        if (reminders.Length == 0 && !notice.IsPreview) CloseReminderNotice();
        else notice.UpdateCounts(CountReminders(false), CountReminders(true));
    }

    private ReminderCounts CountReminders(bool petitionsOnly) =>
        ReminderAgenda.Count(reminders.Where(entry => entry.IsPetition == petitionsOnly));

    private void ChangeReminderAudience(object sender, SelectionChangedEventArgs e)
    {
        if (!updating) RebuildReminderSections();
    }

    private void RebuildReminderSections()
    {
        var audience = (ReminderAudienceBox.SelectedItem as Choice<ReminderAudience>)?.Value ?? ReminderAudience.All;
        var visible = reminders.Where(entry => audience == ReminderAudience.All || entry.IsPetition == (audience == ReminderAudience.Petitions)).ToArray();
        var petitionsCount = visible.Count(entry => entry.IsPetition);
        ReminderSummaryLine.Text = $"{visible.Length - petitionsCount} nhiệm vụ  ·  {petitionsCount} đơn thư";
        ReminderSections.Children.Clear();
        foreach (var (state, label) in ReminderGroups)
        {
            var rows = visible.Where(entry => entry.State == state).Select(ReminderRow).ToArray();
            var content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = $"{label}  ·  {rows.Length}",
                Style = (Style)FindResource("SectionTitle"),
                Margin = new Thickness(0, 0, 0, 9)
            });
            if (rows.Length > 0)
                content.Children.Add(new ItemsControl { ItemsSource = rows, ItemTemplate = (DataTemplate)FindResource("QueueItem") });
            else
                content.Children.Add(new TextBlock { Text = "Không có mục nào.", Style = (Style)FindResource("Caption") });
            ReminderSections.Children.Add(new Border { Child = content, Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 0, 10) });
        }
    }

    private QueueLine ReminderRow(ReminderEntry entry)
    {
        var (accent, tint) = StatusColors(entry.State);
        var date = WorkItem.Format(entry.Due);
        if (entry.Item is WorkItem task)
            return new QueueLine(task, task.Title, $"Nhiệm vụ  ·  {task.Party}  ·  {date}", entry.DeadlineLabel(today), accent, tint);

        var petition = (Petition)entry.Item;
        var title = petition.Content.Length == 0 ? "Hồ sơ đơn thư" : petition.Content;
        var reference = petition.Number.Length == 0 ? "" : $"  ·  STT {petition.Number}";
        return new QueueLine(petition, title, $"Đơn thư{reference}  ·  Hạn {date}", entry.DeadlineLabel(today), accent, tint);
    }

    private void OpenReminderPage()
    {
        if (reminderNotice is { IsPreview: false } notice) notice.Close();
        ReminderAudienceBox.SelectedIndex = 0;
        ReminderNav.IsChecked = true;
    }

    private void NotificationsChanged(object sender, RoutedEventArgs e)
    {
        if (updating) return;
        try
        {
            var enabled = NotificationsBox.IsChecked == true;
            localStore.SetSetting("notifications", enabled ? "on" : "off");
            if (enabled) NotifyIfDue();
            else CloseReminderNotice();
        }
        catch (Exception error) { ReportFailure("Lưu tùy chọn thông báo", error); }
    }

    private string ReminderDateKey => today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private void NotifyIfDue()
    {
        if (WorkItem.Today != today) Refresh();
        if (verification || installingUpdate || backupBusy || sharing?.Remote is { HasSnapshot: false } || sharing?.Remote?.ConnectionError is not null ||
            NotificationsBox.IsChecked != true || reminders.Length == 0 ||
            reminderNotice is not null || acknowledgedReminderDate == ReminderDateKey) return;
        try { ShowReminderNotice(preview: false); }
        catch (Exception error) { FooterText.Text = $"Chưa mở được thông báo nhắc việc. {error.Message}"; }
    }

    private void PreviewReminder(object sender, RoutedEventArgs e)
    {
        try { ShowReminderNotice(preview: true); }
        catch (Exception error) { ReportFailure("Thử thông báo", error); }
    }

    private void ShowReminderNotice(bool preview)
    {
        if (reminderNotice is { } current)
        {
            if (preview) current.Activate();
            return;
        }
        var notice = new ReminderNotice(preview, CountReminders(false), CountReminders(true), () => Reveal(reminders: true));
        reminderNotice = notice;
        notice.Closed += (_, _) =>
        {
            if (reminderNotice != notice) return;
            reminderNotice = null;
            if (notice.IsPreview) return;
            acknowledgedReminderDate = ReminderDateKey;
            try { localStore.SetSetting(ReminderAcknowledgedKey, acknowledgedReminderDate); }
            catch (Exception error) { FooterText.Text = $"Chưa lưu được xác nhận nhắc việc. {error.Message}"; }
        };
        try { notice.Show(); }
        catch
        {
            reminderNotice = null;
            throw;
        }
    }

    private void CloseReminderNotice()
    {
        var notice = reminderNotice;
        reminderNotice = null;
        notice?.Close();
    }

    internal void VerifyReminderPage()
    {
        var due = today.AddDays(2);
        var fixture = new Petition { Content = "Kiểm tra nhắc đơn thư", Steps = new[] { new PetitionStep { DeadlineText = WorkItem.Format(due) } } };
        localStore.SavePetition(fixture);
        LoadPetitions();
        ScopeBox.SelectedIndex = 1;
        OpenReminderPage();
        Verification.Require(RemindersPage.IsVisible && Filters.Visibility == Visibility.Collapsed &&
            ReminderCount.Text == reminders.Length.ToString(vietnamese) && CountReminders(true).Total > 0 &&
            ScopeBox.SelectedIndex == 1, "reminder agenda and badge include petitions independently of task filters");
        ReminderAudienceBox.SelectedIndex = 2;
        Verification.Require(ReminderSummaryLine.Text.StartsWith("0 nhiệm vụ", StringComparison.Ordinal), "reminder list filters to petitions");
        var group = (StackPanel)((Border)ReminderSections.Children[2]).Child;
        var list = group.Children.OfType<ItemsControl>().Single();
        var row = list.Items.Cast<QueueLine>().Single(candidate => candidate.Item is Petition item && item.Id == fixture.Id);
        UpdateLayout();
        var presenter = (ContentPresenter)list.ItemContainerGenerator.ContainerFromItem(row);
        var button = (Button)presenter.ContentTemplate.FindName("QueueOpenButton", presenter);
        var opened = false;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var editor = Application.Current.Windows.OfType<PetitionEditor>().SingleOrDefault(window => window.Owner == this);
            opened = editor?.ContentBox.Text == fixture.Content;
            editor?.Close();
        }));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verification.Require(opened, "clicking a petition reminder opens its detail form");
        localStore.SavePetition(fixture with { Steps = new[] { fixture.Steps[0] with { Progress = "Hoàn thành" } } });
        LoadPetitions();
        Verification.Require(reminders.All(entry => entry.Item is not Petition petition || petition.Id != fixture.Id), "resolving a petition removes its reminder");
        localStore.SavePetition(fixture);
        LoadPetitions();
    }

    private void VerifyReminderNotice(string output)
    {
        Verification.Require(!IsVisible && NotificationsBox.IsChecked == false && store.GetSetting(ReminderAcknowledgedKey) is null,
            "background reminder test starts with notifications off and no acknowledgment");
        ShowReminderNotice(preview: true);
        Verification.Require(reminderNotice is { IsVisible: true, IsPreview: true }, "manual preview works while daily reminders are off");
        reminderNotice!.DismissButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verification.Require(reminderNotice is null && store.GetSetting(ReminderAcknowledgedKey) is null, "preview does not mark the day as acknowledged");
        NotificationsBox.IsChecked = true;
        var notice = reminderNotice;
        Verification.Require(notice is { IsVisible: true, IsPreview: false, Topmost: true, ShowActivated: false } &&
            new System.Windows.Interop.WindowInteropHelper(notice).Handle != IntPtr.Zero && !IsVisible &&
            notice.TaskSummary.Text == CountReminders(false).Summary && notice.PetitionSummary.Text == CountReminders(true).Summary &&
            store.GetSetting(ReminderAcknowledgedKey) is null, "the desktop reminder appears with both lists while the main window is in the tray");
        Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Verification.CaptureWindow(notice!, System.IO.Path.Combine(output, "reminder-popup.png"));
        notice!.ShowAgendaButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verification.Require(IsVisible && RemindersPage.IsVisible && reminderNotice is null && store.GetSetting(ReminderAcknowledgedKey) == ReminderDateKey,
            "opening the reminder center acknowledges the daily popup");
        NotifyIfDue();
        Verification.Require(reminderNotice is null, "acknowledged reminders are not duplicated on the same day");
    }
}
