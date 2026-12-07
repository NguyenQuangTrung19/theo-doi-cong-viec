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

    private void InitializeSharing()
    {
        SharingCard.Visibility = VisibleIf(sharing is not null);
        if (sharing is null) return;
        UpdateSharingStatus();
        sharedTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        sharedTimer.Tick += ReloadSharedData;
        Closed += (_, _) => sharedTimer.Stop();
        Loaded += async (_, _) =>
        {
            sharedTimer.Start();
            await RefreshSharedAsync();
        };
    }

    private void ConfigureSharing(object sender, RoutedEventArgs e)
    {
        if (sharing is null) return;
        if (importsInProgress > 0 || seedingCloud)
        {
            MessageBox.Show(this, "Hãy chờ nhập Excel xong rồi đổi kết nối.", "Dùng chung dữ liệu");
            return;
        }
        var dialog = new SharingDialog(sharing) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        store = sharing.Store;
        shownHostSnapshot = null;
        shownRemoteSnapshot = sharing.Remote?.Snapshot;
        CloseReminderNotice();
        RefreshSharedLists();
        UpdateSharingStatus();
    }

    private async void SeedCloudData(object sender, RoutedEventArgs e)
    {
        if (sharing?.Remote is not CloudWorkStore { CanSeed: true } cloud || seedingCloud || importsInProgress > 0) return;
        var local = localStore.ReadSharedSnapshot();
        if (MessageBox.Show(this, $"Chuyển {local.Work.Length} nhiệm vụ và {local.Petitions.Length} hồ sơ trên máy này vào bộ dữ liệu Cloudflare đang trống?",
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

    private void CopySharedInvite(object sender, RoutedEventArgs e)
    {
        if (sharing is not { Hosting: true, Host: { } host }) return;
        try
        {
            Clipboard.SetText(host.Invite.Encode());
            FooterText.Text = "Đã sao chép mã kết nối. Chỉ gửi cho người được phép sử dụng dữ liệu.";
        }
        catch (Exception error) { ReportFailure("Sao chép mã kết nối", error); }
    }

    private async void ReloadSharedData(object? sender, EventArgs e) => await RefreshSharedAsync();

    private async Task RefreshSharedAsync()
    {
        if (refreshingShared || sharing is null || sharing.Remote is null && !sharing.Hosting) return;
        refreshingShared = true;
        RefreshSharedButton.IsEnabled = false;
        var remote = sharing.Remote;
        try
        {
            if (remote is not null)
            {
                await remote.RefreshAsync();
                if (ReferenceEquals(sharing.Remote, remote) && !ReferenceEquals(shownRemoteSnapshot, remote.Snapshot))
                {
                    shownRemoteSnapshot = remote.Snapshot;
                    RefreshSharedLists();
                }
            }
            else
            {
                var state = await Task.Run(() => JsonSerializer.Serialize(localStore.ReadSharedSnapshot(), WorkStore.ModelJson));
                if (sharing.Hosting && state != shownHostSnapshot)
                {
                    shownHostSnapshot = state;
                    RefreshSharedLists();
                }
            }
        }
        catch (Exception error)
        {
            if (remote is null && sharing.Hosting) FooterText.Text = $"Chưa tải được dữ liệu. {error.Message}";
        }
        finally
        {
            refreshingShared = false;
            RefreshSharedButton.IsEnabled = true;
            UpdateSharingStatus();
        }
    }

    private void RefreshSharedLists()
    {
        LoadItems(selectedId: (WorkGrid.SelectedItem as TaskLine)?.Id);
        LoadPetitions(PetitionFooter.Text, (PetitionGrid.SelectedItem as PetitionLine)?.Id);
        NotifyIfDue();
    }

    private void UpdateSharingStatus()
    {
        var remote = sharing?.Remote;
        var cloud = remote as CloudWorkStore;
        var online = remote is { HasSnapshot: true, ConnectionError: null };
        var hasData = remote?.HasSnapshot != false;
        DashboardNav.IsEnabled = TasksNav.IsEnabled = PetitionsNav.IsEnabled = ReminderNav.IsEnabled = ExcelCard.IsEnabled = hasData && !seedingCloud;
        SharingSettingsButton.IsEnabled = !seedingCloud;
        BackupCard.Visibility = VisibleIf(remote is null || cloud is not null);
        BackupButton.IsEnabled = hasData && !seedingCloud;
        RestoreBackupButton.Visibility = VisibleIf(cloud is null);
        BackupHelp.Text = cloud is null ? "Lưu một bản sao để chuyển máy hoặc khôi phục dữ liệu đã lưu." : "Tải bản sao dữ liệu chung đang lưu trên Cloudflare.";
        SeedCloudButton.Visibility = VisibleIf(cloud?.CanSeed == true);
        SeedCloudButton.IsEnabled = online && !seedingCloud;
        CopyInviteButton.Visibility = VisibleIf(sharing?.Hosting == true);
        RefreshSharedButton.Visibility = VisibleIf(remote is not null || sharing?.Hosting == true);
        if (cloud is not null)
        {
            SourceStatus.Text = online ? "Dữ liệu qua Cloudflare" : "Cloudflare chưa kết nối";
            SharingStatus.Text = seedingCloud ? "Đang chuyển dữ liệu lên Cloudflare…" :
                online ? (cloud.CanSeed ? "Đã kết nối Cloudflare. Bộ dữ liệu đang trống. Có thể chuyển dữ liệu từ máy đang giữ bản gốc." :
                    "Đã kết nối Cloudflare. Các máy đang kết nối cùng mã tự tải thay đổi.") :
                (cloud.ConnectionError ?? "Đang tải dữ liệu từ Cloudflare…") +
                    (hasData ? " Đang hiển thị dữ liệu từ lần tải gần nhất." : "");
        }
        else if (remote is not null)
        {
            SourceStatus.Text = online ? "Dữ liệu dùng chung" : "Máy chủ chưa kết nối";
            SharingStatus.Text = online
                ? $"Đã kết nối máy chủ {sharing!.Client!.Address}. Thay đổi tự cập nhật trên hai máy."
                : (remote.ConnectionError ?? "Đang tải dữ liệu từ máy chủ…") +
                    (hasData ? " Đang hiển thị dữ liệu từ lần tải gần nhất." : "");
        }
        else if (sharing?.Host is { } host)
        {
            SourceStatus.Text = sharing.Hosting ? "Máy chủ dữ liệu" : "Máy chủ chưa mở";
            SharingStatus.Text = sharing.HostError ??
                $"Đang chia sẻ dữ liệu tại {host.Invite.Address}:{host.Invite.Port}. Sao chép mã để kết nối máy thứ hai.";
        }
        else
        {
            SourceStatus.Text = "Dữ liệu lưu trên máy";
            SharingStatus.Text = "Kết nối với một máy Windows khác qua cùng mạng riêng (VPN).";
        }
    }
}
