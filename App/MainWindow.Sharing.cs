using System;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace DangUy;

public partial class MainWindow
{
    private readonly SharingSession? sharing;
    private DispatcherTimer? sharedTimer;
    private bool refreshingShared;
    private bool seedingCloud;
    private int importsInProgress;
    private ShareSnapshot? shownRemoteSnapshot;
    private string? shownHostSnapshot;
    private bool IsAdmin => sharing?.IsAdmin != false;

    private void InitializeSharing()
    {
        SharingCard.Visibility = VisibleIf(sharing is not null);
        if (sharing is null) return;
        UpdateSharingStatus();
        sharedTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        sharedTimer.Tick += async (_, _) => await RefreshSharedAsync();
        Closed += (_, _) => sharedTimer.Stop();
        Loaded += async (_, _) =>
        {
            sharedTimer.Start();
            await RefreshSharedAsync();
        };
    }

    private void ConfigureSharing(object sender, RoutedEventArgs e) => OpenSharingSettings(preferSignIn: false);

    private void SignIn(object sender, RoutedEventArgs e) => OpenSharingSettings(preferSignIn: true);

    private void OpenSharingSettings(bool preferSignIn)
    {
        if (sharing is null) return;
        if (importsInProgress > 0 || seedingCloud)
        {
            MessageBox.Show(this, "Hãy chờ nhập Excel xong rồi đổi kết nối.", "Dùng chung dữ liệu");
            return;
        }
        var dialog = new SharingDialog(sharing, preferSignIn) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        ApplySharingConnection();
    }

    private async void SignOut(object sender, RoutedEventArgs e)
    {
        if (sharing?.Remote is null || importsInProgress > 0 || seedingCloud) return;
        SignOutButton.IsEnabled = false;
        try
        {
            await sharing.UseLocalAsync();
            ApplySharingConnection();
            FooterText.Text = "Đã đăng xuất khỏi dữ liệu dùng chung.";
        }
        catch (Exception error) { ReportFailure("Đăng xuất", error); }
        finally { SignOutButton.IsEnabled = true; }
    }

    private void ApplySharingConnection()
    {
        if (sharing is null) return;
        store = sharing.Store;
        shownHostSnapshot = null;
        shownRemoteSnapshot = sharing.Remote?.Snapshot;
        CloseReminderNotice();
        RefreshSharedLists();
        UpdateSharingStatus();
    }

    private async void SeedCloudData(object sender, RoutedEventArgs e)
    {
        if (sharing?.Remote is not CloudWorkStore { Role: ShareRole.Admin, CanSeed: true } cloud || seedingCloud || importsInProgress > 0) return;
        var local = localStore.ReadSharedSnapshot();
        if (MessageBox.Show(this, $"Chuyển {local.Work.Length} nhiệm vụ, {local.Petitions.Length} hồ sơ và {local.Submissions.Length} nội dung trình trên máy này vào bộ dữ liệu Cloudflare đang trống?",
            "Chuyển dữ liệu dùng chung", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        seedingCloud = true;
        UpdateSharingStatus();
        try
        {
            await cloud.SeedAsync(localStore);
            shownRemoteSnapshot = cloud.Snapshot;
            RefreshSharedLists();
            FooterText.Text = "Đã chuyển dữ liệu lên Cloudflare.";
        }
        catch (Exception error) { ReportFailure("Chuyển dữ liệu lên Cloudflare", error); }
        finally
        {
            seedingCloud = false;
            UpdateSharingStatus();
        }
    }

    private void ManageMembers(object sender, RoutedEventArgs e)
    {
        if (sharing?.CanManageMembers != true) return;
        new MemberAccessDialog(sharing) { Owner = this }.ShowDialog();
    }

    private async void ReloadSharedData(object sender, RoutedEventArgs e) => await RefreshSharedAsync(manual: true);

    private async Task RefreshSharedAsync(bool manual = false)
    {
        if (refreshingShared || seedingCloud || backupBusy || installingUpdate || sharing is null || sharing.Remote is null && !sharing.Hosting) return;
        refreshingShared = true;
        UpdateRefreshButtons();
        var remote = sharing.Remote;
        try
        {
            if (remote is not null)
            {
                await remote.RefreshAsync();
                if (!ReferenceEquals(sharing.Remote, remote)) return;
                if (!ReferenceEquals(shownRemoteSnapshot, remote.Snapshot))
                {
                    shownRemoteSnapshot = remote.Snapshot;
                    RefreshSharedLists();
                }
            }
            else
            {
                var state = await Task.Run(() => JsonSerializer.Serialize(localStore.ReadSharedSnapshot(), WorkStore.ModelJson));
                if (!sharing.Hosting) return;
                if (state != shownHostSnapshot)
                {
                    shownHostSnapshot = state;
                    RefreshSharedLists();
                }
            }
            if (manual) ShowPageMessage("Đã làm mới dữ liệu.");
        }
        catch (Exception error)
        {
            if (remote is null ? !sharing.Hosting : !ReferenceEquals(sharing.Remote, remote)) return;
            var message = remote?.ConnectionError ?? $"Chưa tải được dữ liệu. {error.Message}";
            if (manual) ShowPageMessage(message);
            else if (remote is null) FooterText.Text = message;
        }
        finally
        {
            refreshingShared = false;
            UpdateSharingStatus();
        }
    }

    private void ShowPageMessage(string message)
    {
        if (PetitionsPage.IsVisible) PetitionFooter.Text = message;
        else if (SubmissionsPage.IsVisible) SubmissionFooter.Text = message;
        else FooterText.Text = message;
    }

    private void UpdateRefreshButtons()
    {
        RefreshHeaderButton.Visibility = RefreshSharedButton.Visibility = VisibleIf(sharing?.Remote is not null || sharing?.Hosting == true);
        RefreshHeaderButton.IsEnabled = RefreshSharedButton.IsEnabled = !refreshingShared && !seedingCloud;
    }

    private void RefreshSharedLists()
    {
        LoadItems(selectedId: (WorkGrid.SelectedItem as TaskLine)?.Id);
        LoadPetitions(PetitionFooter.Text, (PetitionGrid.SelectedItem as PetitionLine)?.Id);
        LoadSubmissions(SubmissionFooter.Text, (SubmissionGrid.SelectedItem as SubmissionLine)?.Id);
        NotifyIfDue();
    }

    private void UpdateSharingStatus()
    {
        var remote = sharing?.Remote;
        var cloud = remote as CloudWorkStore;
        var online = remote is { HasSnapshot: true, ConnectionError: null };
        var hasData = remote?.HasSnapshot != false;
        DashboardNav.IsEnabled = TasksNav.IsEnabled = PetitionsNav.IsEnabled = SubmissionsNav.IsEnabled = ReminderNav.IsEnabled = ExcelCard.IsEnabled = hasData && !seedingCloud;
        SharingSettingsButton.IsEnabled = !seedingCloud;
        BackupCard.Visibility = VisibleIf(IsAdmin);
        BackupButton.IsEnabled = RestoreBackupButton.IsEnabled = hasData && !seedingCloud;
        BackupScope.Text = cloud is not null ? "Dữ liệu chung trên Cloudflare" :
            remote is not null || sharing?.Hosting == true ? "Dữ liệu chung trên máy chủ" : "Dữ liệu trên máy này";
        SeedCloudButton.Visibility = VisibleIf(IsAdmin && cloud?.CanSeed == true);
        SeedCloudButton.IsEnabled = online && !seedingCloud;
        ManageMembersButton.Visibility = VisibleIf(sharing?.CanManageMembers == true);
        ManageMembersButton.IsEnabled = (online || sharing?.Hosting == true) && !seedingCloud;
        SignInNavButton.Visibility = VisibleIf(remote is null && sharing?.Hosting != true);
        SignOutButton.Visibility = VisibleIf(remote is not null);
        SharingRoleText.Visibility = VisibleIf(remote is not null || sharing?.Hosting == true);
        var roleLabel = remote is null ? "Vai trò: Admin" : remote.Role switch
        {
            ShareRole.Admin => "Vai trò: Admin",
            ShareRole.Specialist => "Vai trò: Chuyên viên",
            _ => hasData ? SharedAccess.UpdateRequired : "Chưa xác nhận vai trò."
        };
        SharingRoleText.Text = remote is not null && sharing?.Username is { } username ? $"{username} · {roleLabel}" : roleLabel;
        if (remote is { Role: ShareRole.Admin, SupportsAccounts: false })
            SharingRoleText.Text += " · Cập nhật máy chủ để thêm tài khoản.";
        UpdateWriteActions();
        UpdateRefreshButtons();
        if (cloud is not null)
        {
            SourceStatus.Text = online ? "Dữ liệu qua Cloudflare" : "Cloudflare chưa kết nối";
            SharingStatus.Text = seedingCloud ? "Đang chuyển dữ liệu lên Cloudflare…" :
                online ? (cloud.CanSeed ? "Đã kết nối Cloudflare. Bộ dữ liệu đang trống. Có thể chuyển dữ liệu từ máy đang giữ bản gốc." :
                    "Đã kết nối Cloudflare. Thay đổi được tự động cập nhật.") :
                (cloud.ConnectionError ?? "Đang tải dữ liệu từ Cloudflare…") +
                    (hasData ? " Đang hiển thị dữ liệu từ lần tải gần nhất." : "");
        }
        else if (remote is not null)
        {
            SourceStatus.Text = online ? "Dữ liệu dùng chung" : "Máy chủ chưa kết nối";
            SharingStatus.Text = online
                ? $"Đã kết nối máy chủ {sharing!.Client!.Address}. Thay đổi được tự động cập nhật."
                : (remote.ConnectionError ?? "Đang tải dữ liệu từ máy chủ…") +
                    (hasData ? " Đang hiển thị dữ liệu từ lần tải gần nhất." : "");
        }
        else if (sharing?.Host is { } host)
        {
            SourceStatus.Text = sharing.Hosting ? "Máy chủ dữ liệu" : "Máy chủ chưa mở";
            SharingStatus.Text = sharing.HostError ??
                $"Đang chia sẻ dữ liệu tại {host.Invite.Address}:{host.Invite.Port}. Vào Quản lý người dùng để thêm tài khoản.";
        }
        else
        {
            SourceStatus.Text = "Dữ liệu lưu trên máy";
            SharingStatus.Text = "Kết nối với một máy Windows khác qua cùng mạng riêng (VPN).";
        }
    }

    private void UpdateWriteActions()
    {
        NewButton.Visibility = VisibleIf(IsAdmin && (DashboardPage.Visibility == Visibility.Visible || TasksPage.Visibility == Visibility.Visible ||
            PetitionsPage.Visibility == Visibility.Visible || SubmissionsPage.Visibility == Visibility.Visible));
        TaskDocumentButton.Visibility = WorkDeleteButton.Visibility = PetitionDeleteButton.Visibility = ImportButton.Visibility = PetitionImportButton.Visibility = VisibleIf(IsAdmin);
        SubmissionDeleteButton.Visibility = SubmissionImportButton.Visibility = VisibleIf(IsAdmin);
        UndoSubmissionDeleteButton.Visibility = VisibleIf(IsAdmin && store.HasDeletedSubmissions());
        UndoWorkDeleteButton.Visibility = VisibleIf(IsAdmin && store.HasDeletedWork());
        UndoPetitionDeleteButton.Visibility = VisibleIf(IsAdmin && store.HasDeletedPetitions());
        ExcelHelp.Text = IsAdmin ? "Nhập từ mẫu hai sheet công việc. Tệp xuất lấy các nhiệm vụ theo bộ lọc đang chọn ở mục Nhiệm vụ." :
            "Tệp xuất lấy các nhiệm vụ theo bộ lọc đang chọn ở mục Nhiệm vụ.";
    }
}
