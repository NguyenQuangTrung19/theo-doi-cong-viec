using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DangUy;

public partial class MainWindow : Window
{
    private const string DarkModeSetting = "dark-mode";
    private readonly WorkStore localStore;
    private IWorkStore store;
    private readonly CultureInfo vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private readonly DispatcherTimer timer;
    private readonly Forms.NotifyIcon? tray;
    private readonly System.Drawing.Icon? trayIcon;
    private IReadOnlyList<WorkItem> items = Array.Empty<WorkItem>();
    private HashSet<string> relatedKeys = new(StringComparer.Ordinal);
    private DateOnly today = WorkItem.Today;
    private bool updating = true;
    private bool updatingSelectAll;
    private bool updatingGridChecks;
    private bool exiting;
    private readonly bool verification;

    private enum TaskFilter { All, Open, InProgress, Completed, CompletedOnTime, CompletedLate, Overdue, Today, Urgent, Upcoming, Soon, Undated, Paused, Cancelled, Review, Custom }
    private sealed record Choice<T>(T Value, string Label);
    private static readonly Choice<TaskFilter>[] WorkStatusFilters =
    [
        new(TaskFilter.All, "Mọi trạng thái"), new(TaskFilter.Open, "Việc đang mở"), new(TaskFilter.InProgress, "Đang thực hiện"),
        new(TaskFilter.Completed, "Đã hoàn thành"), new(TaskFilter.CompletedOnTime, "Hoàn thành đúng hạn"), new(TaskFilter.CompletedLate, "Hoàn thành trễ"),
        new(TaskFilter.Overdue, "Quá hạn"), new(TaskFilter.Today, "Đến hạn hôm nay"),
        new(TaskFilter.Urgent, "Còn 1–3 ngày"), new(TaskFilter.Upcoming, "Còn 4–7 ngày"), new(TaskFilter.Soon, "Đến hạn trong 7 ngày"), new(TaskFilter.Undated, "Chưa có hạn cụ thể"),
        new(TaskFilter.Paused, "Tạm hoãn"), new(TaskFilter.Cancelled, "Đã hủy"), new(TaskFilter.Review, "Dữ liệu cần rà soát")
    ];
    private sealed record ScopeStat(string Label, double Rate, string TotalLabel);
    private sealed record OwnerStat(string Name, string Scope, int Total, int Done, int Overdue);
    private sealed record ChartRow(TaskFilter Filter, string Label, int Count, Brush Fill, double Scale = 0)
    {
        public string Tooltip => $"{Label} · {Count} nhiệm vụ. Bấm để mở danh sách.";
    }
    private sealed record QueueLine(object Item, string Title, string Context, string Deadline, Brush Accent, Brush Tint);
    private sealed record TaskLine(WorkItem Item, string Code, string Title, string Party, string Due, DateOnly DueSort, string Deadline, Brush Accent) : ICheckableRow
    {
        public string Id => Item.Id;
        public RowCheck Check { get; } = new();
    }

    private interface ICheckableRow
    {
        string Id { get; }
        RowCheck Check { get; }
    }

    private sealed class RowCheck : INotifyPropertyChanged
    {
        private bool isChecked;
        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsChecked
        {
            get => isChecked;
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }
    }

    internal MainWindow(WorkStore store, bool verification = false, SharingSession? sharing = null)
    {
        localStore = store;
        this.sharing = sharing;
        this.store = sharing?.Store ?? store;
        this.verification = verification;
        var app = (App)Application.Current;
        app.ApplyDarkMode(localStore.GetSetting(DarkModeSetting) == "on");
        InitializeComponent();
        UpdateAppearanceButton(app.IsDarkMode);
        WorkSelectionSummary.Text = PetitionSelectionSummary.Text = SelectionSummary(0);
        var version = GetType().Assembly.GetName().Version!;
        VersionText.Text = $"Phiên bản {version.ToString(3)}";
        LoadReminderSettings();

        using var iconResource = GetType().Assembly.GetManifestResourceStream("DangUy.App.ico")!;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(iconResource,
            System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        if (!verification)
        {
            iconResource.Position = 0;
            trayIcon = new System.Drawing.Icon(iconResource, Forms.SystemInformation.SmallIconSize);
            tray = new Forms.NotifyIcon { Text = "Theo dõi công việc", Icon = trayIcon, Visible = true };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Mở ứng dụng", null, (_, _) => Dispatcher.Invoke(() => Reveal()));
            menu.Items.Add("Mở nhắc việc", null, (_, _) => Dispatcher.Invoke(() => Reveal(reminders: true)));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Thoát", null, (_, _) => Dispatcher.Invoke(ExitApplication));
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (_, _) => Dispatcher.Invoke(() => Reveal());
        }

        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        timer.Tick += (_, _) => NotifyIfDue();
        Closed += (_, _) =>
        {
            timer.Stop();
            CloseReminderNotice();
            tray?.ContextMenuStrip?.Dispose();
            tray?.Dispose();
            trayIcon?.Dispose();
        };
        ReminderAudienceBox.ItemsSource = new Choice<ReminderAudience>[] { new(ReminderAudience.All, "Tất cả"), new(ReminderAudience.Tasks, "Nhiệm vụ"), new(ReminderAudience.Petitions, "Đơn thư") };
        ReminderAudienceBox.SelectedIndex = 0;
        LoadItems();
        LoadPetitions();
        if (sharing?.Remote is { HasSnapshot: false }) DataNav.IsChecked = true;
        ShowPage(sharing?.Remote is { HasSnapshot: false } ? 3 : 0);
        InitializeSharing();
        if (!verification)
        {
            Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(NotifyIfDue));
            timer.Start();
        }
    }

    private void ToggleAppearance(object sender, RoutedEventArgs e)
    {
        var app = (App)Application.Current;
        var enableDarkMode = !app.IsDarkMode;
        try
        {
            app.ApplyDarkMode(enableDarkMode);
            localStore.SetSetting(DarkModeSetting, enableDarkMode ? "on" : "off");
        }
        catch (Exception error)
        {
            app.ApplyDarkMode(!enableDarkMode);
            ReportFailure("Lưu giao diện", error);
            return;
        }

        UpdateAppearanceButton(app.IsDarkMode);
        Refresh();
        RefreshPetitions();
        RebuildReminderSections();
    }

    private void UpdateAppearanceButton(bool darkMode)
    {
        AppearanceButton.Content = darkMode ? "Chế độ sáng" : "Chế độ tối";
        ButtonIcon.SetGlyph(AppearanceButton, (Geometry)FindResource(darkMode ? "IconSun" : "IconMoon"));
    }

    private void LoadItems(string? message = null, string? selectedId = null)
    {
        UndoWorkDeleteButton.Visibility = VisibleIf(IsAdmin && store.HasDeletedWork());
        updating = true;
        items = store.Load();
        relatedKeys = items.Select(RelatedKey).Where(key => key.Length > 0).GroupBy(key => key, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        PopulateWorkFilters();
        PopulateOwners();
        updating = false;
        Refresh(selectedId);
        RefreshReminderAgenda();
        if (message is not null) FooterText.Text = message;
    }

    private string? SelectedScope => (ScopeBox.SelectedItem as Choice<string?>)?.Value;
    private string? SelectedOrigin => (WorkOriginFilter.SelectedItem as Choice<string?>)?.Value;
    private string? SelectedWorkCategory => (WorkCategoryFilter.SelectedItem as Choice<string?>)?.Value;
    private IEnumerable<WorkItem> ScopedItems => items.Where(item => SelectedScope is null || SelectionCatalog.Equality.Equals(SelectedScope, item.ScopeChoice));

    private void PopulateWorkFilters()
    {
        PopulateLabelFilter(ScopeBox, "Tất cả phạm vi", Enum.GetValues<WorkScope>().Select(WorkItem.ScopeName), items.Select(item => item.CustomScope));
        PopulateLabelFilter(WorkOriginFilter, "Tất cả nguồn",
            new[] { WorkOrigin.CityPartyCommittee, WorkOrigin.Commune, WorkOrigin.Unassigned }.Select(WorkItem.OriginName), items.Select(item => item.CustomOrigin));
        PopulateLabelFilter(WorkCategoryFilter, "Tất cả nhóm", [], items.Select(item => item.Category));
        var statuses = FilterLabels(items.Select(item => item.CustomStatus)).Select(label => new Choice<TaskFilter>(TaskFilter.Custom, label));
        PopulateStatusFilter(StatusBox, WorkStatusFilters.Concat(statuses).ToArray());
    }

    private IEnumerable<string> FilterLabels(IEnumerable<string?> values) => values.OfType<string>().Select(label => label.Trim())
        .Where(label => label.Length > 0).Distinct(SelectionCatalog.Equality).OrderBy(label => label, StringComparer.Create(vietnamese, true));

    private void PopulateLabelFilter(ComboBox box, string all, IEnumerable<string> defaults, IEnumerable<string?> custom)
    {
        var previous = (box.SelectedItem as Choice<string?>)?.Value;
        var labels = defaults.Concat(FilterLabels(custom)).Distinct(SelectionCatalog.Equality);
        var choices = labels.Select(label => new Choice<string?>(label, label)).Prepend(new Choice<string?>(null, all)).ToArray();
        box.ItemsSource = choices;
        box.SelectedItem = choices.FirstOrDefault(choice => SelectionCatalog.Equality.Equals(choice.Value, previous)) ?? choices[0];
    }

    private static void PopulateStatusFilter<T>(ComboBox box, Choice<T>[] choices)
    {
        var previous = box.SelectedItem as Choice<T>;
        box.ItemsSource = choices;
        box.SelectedItem = previous is null ? choices[0] : choices.FirstOrDefault(choice =>
            EqualityComparer<T>.Default.Equals(choice.Value, previous.Value) && SelectionCatalog.Equality.Equals(choice.Label, previous.Label)) ?? choices[0];
    }

    private void PopulateOwners()
    {
        var previous = OwnerBox.SelectedItem as string;
        var parties = ScopedItems.SelectMany(item => WorkItem.SplitOwners(item.Owners)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(owner => owner, StringComparer.Create(vietnamese, true));
        var choices = new[] { "Tất cả phụ trách", "Chưa phân công" }.Concat(parties).ToList();
        OwnerBox.ItemsSource = choices;
        OwnerBox.SelectedItem = previous is not null && choices.Contains(previous) ? previous : choices[0];
    }

    private WorkItem[] Filtered()
    {
        var owner = OwnerBox.SelectedItem as string;
        var origin = SelectedOrigin;
        return ScopedItems.Where(item => (origin is null || SelectionCatalog.Equality.Equals(item.OriginLabel, origin)) && MatchesWorkDates(item, workDates) &&
            (owner is null or "Tất cả phụ trách" || (owner == "Chưa phân công" ? item.Owners.Length == 0 : WorkItem.SplitOwners(item.Owners).Contains(owner, StringComparer.OrdinalIgnoreCase)))).ToArray();
    }

    private IEnumerable<WorkItem> TaskResults(IEnumerable<WorkItem> source)
    {
        var status = StatusBox.SelectedItem as Choice<TaskFilter>;
        var mode = status?.Value ?? TaskFilter.All;
        var category = SelectedWorkCategory;
        var search = WorkItem.SearchKey(SearchBox.Text.Trim()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var item in source)
        {
            if (category is not null && !SelectionCatalog.Equality.Equals(item.Category.Trim(), category)) continue;
            var deadline = item.Deadline(today);
            var match = mode switch
            {
                TaskFilter.Open => IsOpen(deadline), TaskFilter.InProgress => IsInProgress(deadline), TaskFilter.Completed => deadline == DeadlineState.Completed,
                TaskFilter.CompletedOnTime => deadline == DeadlineState.Completed && item.Completed <= item.Due,
                TaskFilter.CompletedLate => deadline == DeadlineState.Completed && item.Completed > item.Due,
                TaskFilter.Overdue => deadline == DeadlineState.Overdue, TaskFilter.Today => deadline == DeadlineState.Today,
                TaskFilter.Urgent => deadline == DeadlineState.Urgent, TaskFilter.Upcoming => deadline == DeadlineState.Soon, TaskFilter.Soon => IsSoon(deadline),
                TaskFilter.Undated => deadline == DeadlineState.Unscheduled, TaskFilter.Paused => deadline == DeadlineState.Paused,
                TaskFilter.Cancelled => deadline == DeadlineState.Cancelled, TaskFilter.Review => item.NeedsReview() || relatedKeys.Contains(RelatedKey(item)),
                TaskFilter.Custom => SelectionCatalog.Equality.Equals(item.CustomStatus?.Trim(), status!.Label), _ => true
            };
            if (!match) continue;
            var haystack = search.Length == 0 ? "" : WorkItem.SearchKey($"{item.Code} {item.Title} {item.Owners} {item.Category}");
            if (search.All(term => haystack.Contains(term, StringComparison.Ordinal))) yield return item;
        }
    }

    private void Refresh(string? selectedId = null)
    {
        if (updating) return;
        var previousDay = today;
        today = WorkItem.Today;
        var filtered = Filtered();
        var deadlines = filtered.Select(item => item.Deadline(today)).ToArray();
        var finished = deadlines.Count(s => s == DeadlineState.Completed);
        var overdue = deadlines.Count(s => s == DeadlineState.Overdue);
        var dueToday = deadlines.Count(s => s == DeadlineState.Today);
        var soon = deadlines.Count(IsSoon);
        DateHeading.Text = today.ToString("dddd, d 'tháng' M, yyyy", vietnamese);
        TotalMetric.Text = filtered.Length.ToString(vietnamese);
        DoneDetail.Text = filtered.Length == 0 ? "Không có nhiệm vụ khớp bộ lọc" : $"{(double)finished / filtered.Length:P0} đã hoàn thành";
        UpdateCharts(deadlines, finished, overdue, dueToday, soon);
        ScopeStats.ItemsSource = ScopeBox.Items.Cast<Choice<string?>>().Select(choice => choice.Value).OfType<string>()
            .Where(scope => SelectedScope is null || SelectionCatalog.Equality.Equals(scope, SelectedScope)).Select(scope =>
        {
            var group = filtered.Where(item => SelectionCatalog.Equality.Equals(item.ScopeChoice, scope)).ToArray();
            var done = group.Count(item => item.Deadline(today) == DeadlineState.Completed);
            return new ScopeStat(scope, group.Length == 0 ? 0 : (double)done / group.Length * 100, $"{done} / {group.Length} việc");
        }).ToArray();
        var selectedOwner = OwnerBox.SelectedItem as string;
        OwnerStats.ItemsSource = filtered.SelectMany(item => (item.Owners.Length == 0 ? new[] { item.Party } : WorkItem.SplitOwners(item.Owners))
                .Select(name => (item, name)))
            .Where(row => selectedOwner is null or "Tất cả phụ trách" || string.Equals(row.name, selectedOwner, StringComparison.OrdinalIgnoreCase))
            .GroupBy(row => (row.item.Scope, row.item.ScopeChoice, row.name)).OrderBy(group => group.Key.Scope).ThenBy(group => group.Key.name, StringComparer.Create(vietnamese, true))
            .Select(group => new OwnerStat(group.Key.name, group.First().item.ScopeDisplay, group.Count(),
                group.Count(row => row.item.Deadline(today) == DeadlineState.Completed), group.Count(row => row.item.Deadline(today) == DeadlineState.Overdue))).ToArray();
        UndatedLink.Content = $"{deadlines.Count(state => state == DeadlineState.Unscheduled)} việc chưa có hạn cụ thể  ›";

        var priorities = SortByDeadline(filtered.Where(item => ReminderAgenda.IsDue(item.Deadline(today)))).ToArray();
        QueueSummary.Text = priorities.Length == 0 ? "Không có việc quá hạn hoặc đến hạn trong 7 ngày." : $"{overdue} quá hạn  ·  {dueToday} đến hạn hôm nay  ·  {soon - dueToday} đến hạn trong 1–7 ngày";
        ShortQueue.ItemsSource = priorities.Take(4).Select(QueueRow).ToArray();

        var gridRows = SortByDeadline(TaskResults(filtered)).Select(GridRow).ToArray();
        RefreshGridRows(WorkGrid, gridRows, selectedId, WorkChecksChanged);
        UpdateWorkSelection();
        GridTotal.Text = gridRows.Length == 0 ? "Không có nhiệm vụ khớp bộ lọc." : $"{gridRows.Length} nhiệm vụ";
        var reviewCount = items.Count(item => item.NeedsReview() || relatedKeys.Contains(RelatedKey(item)));
        FooterText.Text = $"{items.Count} nhiệm vụ  ·  {reviewCount} dòng dữ liệu cần rà soát";
        if (today != previousDay)
        {
            RefreshPetitions();
            RefreshReminderAgenda();
        }
    }

    private void UpdateCharts(DeadlineState[] deadlines, int finished, int overdue, int dueToday, int soon)
    {
        var status = new ChartRow[]
        {
            new(TaskFilter.Completed, "Đã hoàn thành", finished, CompletedColors.Accent),
            new(TaskFilter.InProgress, "Đang thực hiện", deadlines.Count(IsInProgress), ActiveSegmentColor),
            new(TaskFilter.Overdue, "Quá hạn", overdue, OverdueColors.Accent),
            new(TaskFilter.Paused, "Tạm hoãn", deadlines.Count(state => state == DeadlineState.Paused), UrgentChartColor),
            new(TaskFilter.Cancelled, "Đã hủy", deadlines.Count(state => state == DeadlineState.Cancelled), CancelledChartColor)
        };
        StatusLegend.ItemsSource = status;
        StatusDonut.Segments = status.Select(row => (row.Count, row.Fill)).ToArray();
        var horizon = new ChartRow[]
        {
            new(TaskFilter.Overdue, "Quá hạn", overdue, OverdueColors.Accent),
            new(TaskFilter.Today, "Hôm nay", dueToday, UrgentChartColor),
            new(TaskFilter.Urgent, "Còn 1–3 ngày", deadlines.Count(state => state == DeadlineState.Urgent), UrgentChartColor),
            new(TaskFilter.Upcoming, "Còn 4–7 ngày", deadlines.Count(state => state == DeadlineState.Soon), UpcomingChartColor)
        };
        var max = Math.Max(1, horizon.Max(row => row.Count));
        DeadlineChart.ItemsSource = horizon.Select(row => row with { Scale = 100d * row.Count / max }).ToArray();
        HorizonSummary.Text = overdue + soon == 0 ? "Không có việc quá hạn hoặc sắp đến hạn" : $"{overdue} quá hạn · {soon} đến hạn trong 7 ngày";
    }

    private IOrderedEnumerable<WorkItem> SortByDeadline(IEnumerable<WorkItem> source) => source.OrderBy(item => item.Deadline(today))
        .ThenBy(item => item.Due ?? DateOnly.MaxValue).ThenByDescending(item => item.Issued).ThenBy(item => item.SourceRow);

    private TaskLine GridRow(WorkItem item)
    {
        var (accent, _) = StatusColors(item.Deadline(today));
        return new(item, item.Code.Length == 0 ? "—" : item.Code, item.Title, item.Party, item.DueLabel, item.Due ?? DateOnly.MaxValue, item.ProgressLabel(today), accent);
    }

    private QueueLine QueueRow(WorkItem item)
    {
        var (accent, tint) = StatusColors(item.Deadline(today));
        return new(item, item.Title, $"{item.Party}  ·  {WorkItem.Format(item.Due)}", item.DeadlineLabel(today), accent, tint);
    }

    private static (Brush Accent, Brush Tint) OverdueColors => (PaletteBrush("Red"), PaletteBrush("OverdueTint"));
    private static (Brush Accent, Brush Tint) UrgentColors => (PaletteBrush("UrgentAccent"), PaletteBrush("UrgentTint"));
    private static (Brush Accent, Brush Tint) SoonColors => (PaletteBrush("SoonAccent"), PaletteBrush("SoonTint"));
    private static (Brush Accent, Brush Tint) CompletedColors => (PaletteBrush("CompletedAccent"), PaletteBrush("CompletedTint"));
    private static (Brush Accent, Brush Tint) DefaultColors => (PaletteBrush("Muted"), PaletteBrush("DefaultTint"));
    private static Brush ActiveChartColor => PaletteBrush("ActiveChart");
    private static Brush ActiveSegmentColor => PaletteBrush("Brand");
    private static Brush UrgentChartColor => PaletteBrush("UrgentChart");
    private static Brush UpcomingChartColor => PaletteBrush("UpcomingChart");
    private static Brush CancelledChartColor => PaletteBrush("CancelledChart");

    private static Brush PaletteBrush(string key) => (Brush)Application.Current.FindResource(key);

    private static (Brush Accent, Brush Tint) StatusColors(DeadlineState status) => status switch
    {
        DeadlineState.Overdue => OverdueColors, DeadlineState.Today or DeadlineState.Urgent => UrgentColors,
        DeadlineState.Soon => SoonColors, DeadlineState.Completed => CompletedColors, _ => DefaultColors
    };

    private static bool IsOpen(DeadlineState state) => state <= DeadlineState.Unscheduled;
    private static bool IsInProgress(DeadlineState state) => IsOpen(state) && state != DeadlineState.Overdue;
    private static bool IsSoon(DeadlineState state) => state is DeadlineState.Today or DeadlineState.Urgent or DeadlineState.Soon;
    private static string RelatedKey(WorkItem item) => item.Code.Length == 0 ? "" : $"{item.Code.ToUpperInvariant()}\n{string.Join(' ', item.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant()}";

    private void Navigate(object sender, RoutedEventArgs e)
    {
        if (!updating && sender is RadioButton { Tag: string number }) ShowPage(int.Parse(number, CultureInfo.InvariantCulture));
    }

    private void ShowPage(int page)
    {
        if (sharing?.Remote is { HasSnapshot: false }) page = 3;
        DashboardPage.Visibility = VisibleIf(page == 0);
        TasksPage.Visibility = VisibleIf(page == 1);
        RemindersPage.Visibility = VisibleIf(page == 2);
        DataPage.Visibility = VisibleIf(page == 3);
        PetitionsPage.Visibility = PetitionFooter.Visibility = VisibleIf(page == 4);
        FooterText.Visibility = VisibleIf(page != 4);
        Filters.Visibility = VisibleIf(page is 0 or 1);
        ReportButton.Visibility = VisibleIf(page is 0 or 1 or 4);
        NewButton.Visibility = VisibleIf(IsAdmin && page is 0 or 1 or 4);
        if (page == 2 && reminderNotice is { IsPreview: false } notice) notice.Close();
        NewButton.Content = page == 4 ? "Thêm hồ sơ" : "Thêm nhiệm vụ";
        PageHeading.Text = page switch
        {
            1 => "Danh sách nhiệm vụ", 2 => "Nhắc việc", 3 => "Dữ liệu và sao lưu",
            4 => "Theo dõi giải quyết đơn thư", _ => "Tổng quan công việc"
        };
    }

    private static Visibility VisibleIf(bool show) => show ? Visibility.Visible : Visibility.Collapsed;

    private void ScopeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating) return;
        updating = true;
        PopulateOwners();
        updating = false;
        Refresh();
    }

    private void FilterChanged(object sender, SelectionChangedEventArgs e) => Refresh();

    private void ClearFilters(object sender, RoutedEventArgs e)
    {
        updating = true;
        ScopeBox.SelectedIndex = WorkOriginFilter.SelectedIndex = WorkCategoryFilter.SelectedIndex = StatusBox.SelectedIndex = 0;
        SetWorkDates(null);
        PopulateOwners();
        OwnerBox.SelectedIndex = 0;
        SearchBox.Clear();
        updating = false;
        Refresh();
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchHint is not null) SearchHint.Visibility = VisibleIf(SearchBox.Text.Length == 0);
        Refresh();
    }

    private void MetricClicked(object sender, RoutedEventArgs e)
    {
        var tag = ((Button)sender).Tag;
        var filter = tag is TaskFilter chartFilter ? chartFilter : Enum.Parse<TaskFilter>((string)tag);
        updating = true;
        SearchBox.Clear();
        WorkCategoryFilter.SelectedIndex = 0;
        StatusBox.SelectedItem = ((IEnumerable<Choice<TaskFilter>>)StatusBox.ItemsSource).First(item => item.Value == filter);
        updating = false;
        TasksNav.IsChecked = true;
        Refresh();
    }

    private void ShowReminders(object sender, RoutedEventArgs e) => OpenReminderPage();
    private void NewTask(object sender, RoutedEventArgs e)
    {
        if (PetitionsNav.IsChecked == true) EditPetition(null);
        else EditWork(null);
    }
    private void RefreshGridRows<T>(DataGrid grid, T[] rows, string? selectedId, PropertyChangedEventHandler checksChanged) where T : ICheckableRow
    {
        var previous = grid.Items.Cast<T>().ToArray();
        var checkedIds = previous.Where(row => row.Check.IsChecked).Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var selected = selectedId is null
            ? grid.SelectedItems.Cast<T>().Select(row => row.Id).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal) { selectedId };
        updatingGridChecks = true;
        try
        {
            foreach (var row in previous) row.Check.PropertyChanged -= checksChanged;
            grid.ItemsSource = rows;
            grid.UnselectAll();
            foreach (var row in rows)
            {
                row.Check.IsChecked = checkedIds.Contains(row.Id);
                row.Check.PropertyChanged += checksChanged;
                if (selected.Contains(row.Id)) grid.SelectedItems.Add(row);
            }
        }
        finally { updatingGridChecks = false; }
    }

    private void WorkSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateWorkSelection();

    private void WorkChecksChanged(object? sender, PropertyChangedEventArgs e) => ChecksChanged(WorkGrid, UpdateWorkSelection);

    private void UpdateWorkSelection() => UpdateSelectionActions(WorkGrid, EditButton, WorkDeleteButton, WorkSelectionSummary, WorkSelectAllBox);

    private void ChecksChanged(DataGrid grid, Action update)
    {
        if (updatingGridChecks) return;
        updatingGridChecks = true;
        try { grid.UnselectAll(); }
        finally { updatingGridChecks = false; }
        update();
    }

    private static IEnumerable<ICheckableRow> CheckedRows(DataGrid grid) => grid.Items.Cast<ICheckableRow>().Where(row => row.Check.IsChecked);

    private static IEnumerable<T> DeletionRows<T>(DataGrid grid) where T : ICheckableRow
    {
        var checkedRows = CheckedRows(grid).Cast<T>().ToArray();
        return checkedRows.Length > 0 ? checkedRows : grid.SelectedItems.Cast<T>();
    }

    private static ICheckableRow? RowToOpen(DataGrid grid)
    {
        if (grid.SelectedItems.Count == 1) return grid.SelectedItem as ICheckableRow;
        if (grid.SelectedItems.Count > 1) return null;
        var checkedRows = CheckedRows(grid).Take(2).ToArray();
        return checkedRows.Length == 1 ? checkedRows[0] : null;
    }

    private void UpdateSelectionActions(DataGrid grid, Button open, Button delete, TextBlock summary, CheckBox selectAll)
    {
        if (updatingGridChecks) return;
        var checkedCount = CheckedRows(grid).Count();
        var activeCount = grid.SelectedItems.Count;
        open.IsEnabled = activeCount == 1 || (activeCount == 0 && checkedCount == 1);
        delete.IsEnabled = checkedCount > 0 || activeCount > 0;
        summary.Text = checkedCount > 0 ? $"Đã tích {checkedCount} dòng" : SelectionSummary(activeCount);
        UpdateSelectAll(grid, selectAll, checkedCount);
    }

    private void UpdateSelectAll(DataGrid grid, CheckBox selectAll, int checkedCount)
    {
        selectAll.IsEnabled = grid.HasItems;
        updatingSelectAll = true;
        try { selectAll.IsChecked = checkedCount == 0 ? false : checkedCount == grid.Items.Count ? true : null; }
        finally { updatingSelectAll = false; }
    }

    private void ToggleWorkSelection(object sender, RoutedEventArgs e) => ToggleVisibleChecks(WorkGrid, UpdateWorkSelection);

    private void ToggleVisibleChecks(DataGrid grid, Action update)
    {
        if (updatingSelectAll) return;
        var rows = grid.Items.Cast<ICheckableRow>().ToArray();
        var check = rows.Any(row => !row.Check.IsChecked);
        updatingGridChecks = true;
        try
        {
            grid.UnselectAll();
            foreach (var row in rows) row.Check.IsChecked = check;
        }
        finally { updatingGridChecks = false; }
        update();
    }

    private static string SelectionSummary(int count) => count == 0
        ? "Tích ô đầu dòng để chọn · Ô trên tiêu đề chọn tất cả"
        : $"Đã chọn {count} dòng";

    private void OpenSelected(object sender, RoutedEventArgs e) { if (RowToOpen(WorkGrid) is TaskLine row) EditWork(row.Item); }

    private void DeleteSelectedWork(object sender, RoutedEventArgs e)
    {
        var selected = DeletionRows<TaskLine>(WorkGrid).Select(row => row.Item).ToArray();
        DeleteWork(selected, this);
    }

    private void GridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DetailRow(WorkGrid, e) is { Item: TaskLine row }) EditWork(row.Item);
    }

    private static DataGridRow? DetailRow(DataGrid grid, MouseButtonEventArgs e)
    {
        if (grid.SelectedItems.Count != 1) return null;
        for (var source = e.OriginalSource as DependencyObject; source is Visual; source = VisualTreeHelper.GetParent(source))
        {
            if (source is DataGridRowHeader) return null;
            if (source is DataGridRow row) return row;
        }
        return null;
    }

    private void WorkGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || RowToOpen(WorkGrid) is not TaskLine row) return;
        e.Handled = true;
        EditWork(row.Item);
    }

    private void OpenQueuedItem(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WorkItem item }) EditWork(item);
        else if (sender is Button { Tag: Petition petition }) EditPetition(petition);
    }

    private void EditWork(WorkItem? item)
    {
        if (item is null && !IsAdmin) return;
        IReadOnlyList<string> history;
        try { history = item is null ? Array.Empty<string>() : store.History(item.Id); }
        catch (Exception error) { ReportFailure("Mở nhiệm vụ", error); return; }
        var related = item is null || !relatedKeys.Contains(RelatedKey(item)) ? Array.Empty<WorkItem>() : items.Where(other => other.Id != item.Id && RelatedKey(other) == RelatedKey(item)).ToArray();
        var editor = new WorkEditor(item, SelectedScope ?? WorkItem.ScopeName(WorkScope.Office), SelectedOrigin ?? WorkItem.OriginName(WorkOrigin.Unassigned), related,
            history, items, new SelectionCatalog(store),
            item is null || !IsAdmin ? null : owner => DeleteWork([item], owner),
            saved => System.Threading.Tasks.Task.Run(() => store.Save(saved, item)),
            progressOnly: !IsAdmin, readOnly: sharing?.Remote is { Role: null }) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result is not { } saved) return;
        try { LoadItems(item is null ? "Đã thêm nhiệm vụ." : "Đã lưu thay đổi.", saved.Id); }
        catch (Exception error) { ReportFailure("Cập nhật danh sách nhiệm vụ", error); }
    }

    private bool DeleteWork(IReadOnlyList<WorkItem> selected, Window owner)
    {
        if (!IsAdmin || selected.Count == 0) return false;
        const string action = "Xóa nhiệm vụ";
        const string consequence = "Lịch sử thay đổi đi kèm cũng sẽ bị xóa.";
        var first = selected[0];
        var confirmed = selected.Count == 1
            ? ConfirmDeletion(owner, action, first.Title, $"{first.Reference} · {first.Party}", consequence)
            : ConfirmDeletion(owner, action, $"Xóa {selected.Count} nhiệm vụ đã chọn?\n\n{consequence}");
        if (!confirmed) return false;

        int deleted;
        try { deleted = store.DeleteWork(selected); }
        catch (Exception error) { ReportFailure(action, error, owner); return false; }
        try { LoadItems($"Đã xóa {deleted} nhiệm vụ."); }
        catch (Exception error) { ReportFailure("Cập nhật danh sách nhiệm vụ", error, owner); }
        return true;
    }

    private void UndoWorkDeletion(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        try
        {
            var restored = store.UndoWorkDeletion();
            LoadItems($"Đã khôi phục {restored} nhiệm vụ.");
            if (PetitionsPage.IsVisible) PetitionFooter.Text = FooterText.Text;
        }
        catch (Exception error) { ReportFailure("Hoàn tác xóa nhiệm vụ", error); }
    }

    private static bool ConfirmDeletion(Window owner, string action, string content, string reference, string consequence)
    {
        var preview = string.Join(' ', content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (preview.Length > 180) preview = preview[..180] + "…";
        var record = preview.Length == 0 ? reference : $"{preview}\n{reference}";
        return ConfirmDeletion(owner, action, $"{action} sau?\n\n{record}\n\n{consequence}");
    }

    private static bool ConfirmDeletion(Window owner, string action, string message) =>
        MessageBox.Show(owner, message, action,
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void ImportWorkbook(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        var dialog = new OpenFileDialog { Filter = "Bảng tính Excel (*.xlsx)|*.xlsx", Title = "Chọn bảng theo dõi công việc" };
        if (dialog.ShowDialog(this) != true) return;
        importsInProgress++;
        ImportButton.IsEnabled = false;
        FooterText.Text = "Đang đọc bảng tính…";
        try
        {
            var incoming = await System.Threading.Tasks.Task.Run(() => WorkbookData.Read(dialog.FileName));
            var existing = items.Where(item => item.SourceKey.Length > 0).Select(item => item.SourceKey).ToHashSet(StringComparer.Ordinal);
            var knownCodes = items.Concat(incoming).Where(item => RelatedKey(item).Length > 0).GroupBy(RelatedKey).Where(group => group.Select(row => row.SourceKey).Distinct().Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            var preview = new ImportPreview(incoming, existing, knownCodes, RelatedKey) { Owner = this };
            if (preview.ShowDialog() != true) { Refresh(); return; }
            var target = store;
            var count = await System.Threading.Tasks.Task.Run(() => target.Import(incoming));
            LoadItems($"Đã nhập {count} nhiệm vụ. Bỏ qua {incoming.Count - count} dòng đã có.");
        }
        catch (Exception error) { Refresh(); ReportFailure("Nhập bảng tính", error); }
        finally { ImportButton.IsEnabled = true; importsInProgress--; }
    }

    private async void ExportWorkbook(object sender, RoutedEventArgs e)
    {
        var result = SortByDeadline(TaskResults(Filtered())).ToArray();
        if (result.Length == 0) { MessageBox.Show(this, "Không có nhiệm vụ khớp bộ lọc để xuất.", "Xuất danh sách"); return; }
        var dialog = new SaveFileDialog { Filter = "Bảng tính Excel (*.xlsx)|*.xlsx", FileName = $"Danh-sach-nhiem-vu-{today:yyyy-MM-dd}.xlsx" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var date = today;
            await System.Threading.Tasks.Task.Run(() => WorkbookData.Export(dialog.FileName, result, date));
            FooterText.Text = $"Đã xuất {result.Length} nhiệm vụ sang Excel.";
        }
        catch (Exception error) { ReportFailure("Xuất bảng tính", error); }
    }

    private async void MakeBackup(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin) return;
        var cloud = sharing?.Remote as CloudWorkStore;
        if (sharing?.Remote is not null && cloud is null) return;
        var dialog = new SaveFileDialog { Filter = "Bản sao dữ liệu (*.db)|*.db", FileName = $"Sao-luu-cong-viec-{today:yyyy-MM-dd}.db" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (cloud is null) localStore.Backup(dialog.FileName);
            else await cloud.BackupAsync(dialog.FileName);
            FooterText.Text = "Đã tạo bản sao lưu dữ liệu.";
        }
        catch (Exception error) { ReportFailure("Tạo bản sao lưu", error); }
    }

    private void RestoreBackup(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin || sharing?.Remote is not null) return;
        var dialog = new OpenFileDialog { Filter = "Bản sao dữ liệu (*.db)|*.db" };
        if (dialog.ShowDialog(this) != true) return;
        var data = sharing?.Hosting == true ? "Dữ liệu chung của các thiết bị" : "Dữ liệu hiện tại";
        if (MessageBox.Show(this, $"{data} sẽ được thay bằng nội dung của bản sao đã chọn. Tiếp tục khôi phục?", "Khôi phục dữ liệu", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            localStore.Restore(dialog.FileName);
            updating = true;
            CloseReminderNotice();
            LoadReminderSettings();
            LoadItems("Đã khôi phục dữ liệu từ bản sao lưu.");
            LoadPetitions();
        }
        catch (Exception error) { ReportFailure("Khôi phục dữ liệu", error); }
        finally { updating = false; }
    }

    internal void Reveal(bool reminders = false)
    {
        if (reminders) OpenReminderPage();
        ShowInTaskbar = true;
        WindowState = WindowState.Maximized;
        Show();
        Activate();
    }

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && !verification) HideToTray();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (verification || exiting) return;
        e.Cancel = true;
        HideToTray();
    }

    private void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
    }

    private void ExitApplication()
    {
        exiting = true;
        Close();
    }

    private void ReportFailure(string action, Exception error, Window? owner = null) =>
        MessageBox.Show(owner ?? this, error.Message, action, MessageBoxButton.OK, MessageBoxImage.Warning);

    internal void VerifyUi()
    {
        Verification.Require(TotalMetric.Text == items.Count.ToString(vietnamese) && ScopeStats.Items.Count == 2, "dashboard starts with all imported rows");
        Verification.Require(OwnerStats.Items.Count > 0, "dashboard has a per-owner breakdown");
        Verification.Require(StatusDonut.Segments.Sum(row => row.Count) == items.Count && StatusLegend.Items.Count == 5, "status chart counts each item once");
        var bars = DeadlineChart.Items.Cast<ChartRow>().ToArray();
        Verification.Require(bars.Length == 4 && bars.All(bar => bar.Scale is >= 0 and <= 100), "deadline chart has four groups on one scale");
        var container = (ContentPresenter)DeadlineChart.ItemContainerGenerator.ContainerFromIndex(0);
        var chartButton = (Button)container.ContentTemplate.FindName("DeadlineChartButton", container);
        chartButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verification.Require(TasksPage.IsVisible && WorkGrid.Items.Count == bars[0].Count, "clicking the overdue bar opens the matching tasks");
        ClearFilters(this, new RoutedEventArgs());
        DashboardNav.IsChecked = true;
        ScopeBox.SelectedIndex = 1;
        var unitCount = items.Count(item => item.Scope == WorkScope.Unit);
        Verification.Require(TotalMetric.Text == unitCount.ToString(vietnamese) && StatusDonut.Segments.Sum(row => row.Count) == unitCount, "unit filter updates chart totals");
        ScopeBox.SelectedIndex = 2;
        var officeCount = items.Count - unitCount;
        Verification.Require(TotalMetric.Text == officeCount.ToString(vietnamese) && StatusDonut.Segments.Sum(row => row.Count) == officeCount, "office filter updates chart totals");
        ScopeBox.SelectedIndex = 0;
        TasksNav.IsChecked = true;
        Verification.VerifySelectionCheckboxes(WorkGrid, WorkSelectAllBox, WorkSelectionSummary, () => Refresh());
        var sample = items[0];
        SearchBox.Text = WorkItem.SearchKey(sample.Title);
        Verification.Require(TasksPage.IsVisible && WorkGrid.Items.Cast<TaskLine>().Any(row => row.Item.Id == sample.Id), "unaccented search finds the task");
        Reveal(reminders: true);
        Verification.Require(RemindersPage.IsVisible && ReminderSections.Children.Count == 4, "reminders have four deadline groups");
        ClearFilters(this, new RoutedEventArgs());
        DashboardNav.IsChecked = true;
    }

    internal void VerifyWorkOrigin()
    {
        TasksNav.IsChecked = true;
        Verification.Require(WorkGrid.Columns.Any(column => Equals(column.Header, "Nhiệm vụ từ")) &&
            items.All(item => item.Origin == WorkOrigin.Unassigned), "existing tasks start without a source and the task grid has a source column");
        var city = items.First(item => item.Scope == WorkScope.Office);
        var commune = items.First(item => item.Scope == WorkScope.Unit && item.Due.HasValue);
        var editor = new WorkEditor(city, city.ScopeChoice, WorkItem.OriginName(WorkOrigin.Unassigned), [], [], items, new SelectionCatalog(store)) { Owner = this };
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            editor.OriginBox.SelectedItem = WorkItem.OriginName(WorkOrigin.CityPartyCommittee);
            editor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        Verification.Require(editor.ShowDialog() == true && editor.Result?.Origin == WorkOrigin.CityPartyCommittee, "task editor saves the chosen source");
        store.Save(editor.Result!, city);
        store.Save(commune with { Origin = WorkOrigin.Commune }, commune);
        LoadItems();

        WorkOriginFilter.SelectedIndex = 1;
        Verification.Require((WorkGrid.Items.Cast<TaskLine>().Single().Item.OriginLabel, TotalMetric.Text) == ("Thành ủy", "1") &&
            store.History(city.Id).First().Contains("Thành ủy"), "city filter updates the task grid and dashboard");
        WorkOriginFilter.SelectedIndex = 2;
        Verification.Require(WorkGrid.Items.Cast<TaskLine>().Single().Item.OriginLabel == "Xã", "commune filter displays only commune tasks");
        ScopeBox.SelectedIndex = 2;
        Verification.Require(WorkGrid.Items.Count == 0, "task source combines with the scope filter");
        ScopeBox.SelectedIndex = 0;
        var deadline = commune.Due!.Value;
        SetWorkDates(new DateFilter(DateField.Due, DatePeriod.Day, deadline, deadline));
        Refresh();
        Verification.Require(TaskResults(Filtered()).Single().Id == commune.Id, "date and task source filters compose for the grid and Excel export");
        WorkOriginFilter.SelectedIndex = 3;
        SetWorkDates(null);
        Refresh();
        Verification.Require(WorkGrid.Items.Count == items.Count - 2, "unclassified tasks remain available");
        ClearFilters(this, new RoutedEventArgs());
        Verification.Require(WorkOriginFilter.SelectedIndex == 0 && WorkGrid.Items.Count == items.Count, "clearing filters resets task source");
        WorkOriginFilter.SelectedIndex = 2;
    }

    internal void VerifyTray(string output)
    {
        Verification.Require(tray?.Visible == true && WindowState == WindowState.Maximized, "main window starts maximized with notification tray");
        WindowState = WindowState.Normal;
        Reveal();
        Verification.Require(WindowState == WindowState.Maximized, "reopening a restored window maximizes it");
        WindowState = WindowState.Minimized;
        Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Verification.Require(!IsVisible, "minimizing keeps the app in the tray");
        VerifyReminderNotice(output);
        Verification.Require(IsVisible && RemindersPage.IsVisible && WindowState == WindowState.Maximized, "tray opens the reminder page maximized");
        var closed = false;
        Closed += (_, _) => closed = true;
        Close();
        Verification.Require(!closed && !IsVisible, "closing the window keeps reminders in the tray");
        ExitApplication();
        Verification.Require(closed, "the tray exit command closes the application");
    }
}
