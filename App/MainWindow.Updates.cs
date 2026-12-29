using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DangUy;

public partial class MainWindow
{
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    private AppRelease? availableUpdate;
    private bool checkingUpdate;
    private bool installingUpdate;
    private CancellationTokenSource? downloadCancellation;

    private void InitializeUpdates()
    {
        RecoveryButton.Visibility = VisibleIf(Directory.Exists(RecoveryFolder));
        UpdateStatus.Text = $"Phiên bản {AppUpdates.Current} · Tự kiểm tra khi mở và mỗi 6 giờ.";
        if (verification || sharing is null) return;
        updateTimer.Tick += (_, _) => CheckForRelease(false);
        Loaded += (_, _) =>
        {
            updateTimer.Start();
            CheckForRelease(false);
        };
        Closed += (_, _) => updateTimer.Stop();
        if (tray is not null) tray.BalloonTipClicked += (_, _) => Dispatcher.Invoke(() =>
        {
            Reveal();
            DataNav.IsChecked = true;
            UpdateCard.BringIntoView();
        });
    }

    private void CheckUpdates(object sender, RoutedEventArgs e)
    {
        if (installingUpdate) downloadCancellation?.Cancel();
        else CheckForRelease(true);
    }

    private async void CheckForRelease(bool manual)
    {
        if (checkingUpdate || installingUpdate || exiting) return;
        checkingUpdate = true;
        CheckUpdateButton.IsEnabled = InstallUpdateButton.IsEnabled = UpdateNotice.IsEnabled = false;
        if (manual) UpdateStatus.Text = "Đang kiểm tra phiên bản mới…";
        try
        {
            var latest = await AppUpdates.Default.CheckAsync();
            if (exiting) return;
            var notify = latest is not null && latest.Version != availableUpdate?.Version;
            ShowRelease(latest);
            if (notify && tray is not null)
                tray.ShowBalloonTip(9000, "Theo dõi công việc", $"Đã có phiên bản {latest!.Version}. Bấm để xem cập nhật.", Forms.ToolTipIcon.Info);
        }
        catch (Exception error)
        {
            if (manual || availableUpdate is null)
                UpdateStatus.Text = error is InvalidDataException ? error.Message :
                    $"Phiên bản {AppUpdates.Current} · Chưa kết nối được GitHub. Ứng dụng sẽ tự thử lại.";
        }
        finally
        {
            checkingUpdate = false;
            CheckUpdateButton.IsEnabled = InstallUpdateButton.IsEnabled = UpdateNotice.IsEnabled = true;
        }
    }

    internal void ShowRelease(AppRelease? latest)
    {
        availableUpdate = latest;
        UpdateNotice.Visibility = InstallUpdateButton.Visibility = VisibleIf(latest is not null);
        UpdateStatus.Text = latest is null ? $"Đang dùng phiên bản mới nhất ({AppUpdates.Current})." :
            $"Đã có phiên bản {latest.Version} ({latest.Size / 1048576d:0.#} MB). Ứng dụng sẽ tự mở lại sau khi cập nhật.";
        if (latest is not null) UpdateNotice.Content = $"Cập nhật {latest.Version}";
    }

    private void SetUpdatingControls(bool enabled)
    {
        SidebarPanel.IsEnabled = HeaderPanel.IsEnabled = SharingCard.IsEnabled = BackupCard.IsEnabled =
            ExcelCard.IsEnabled = ReminderSettingsCard.IsEnabled = FooterPanel.IsEnabled = enabled;
    }

    private void ShowUpdate(object sender, RoutedEventArgs e)
    {
        DataNav.IsChecked = true;
        UpdateCard.BringIntoView();
        InstallUpdate(sender, e);
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "An empty Assembly.Location is the intended test for a bundled executable.")]
    private async void InstallUpdate(object sender, RoutedEventArgs e)
    {
        if (availableUpdate is not { } release || checkingUpdate || !ReadyForMaintenance()) return;
        var executable = Environment.ProcessPath;
        if (executable is null || typeof(App).Assembly.Location.Length != 0)
        {
            UpdateStatus.Text = "Hãy dùng bản phát hành Windows một tệp để cập nhật tự động.";
            return;
        }
        if (sharing?.Hosting == true && MessageBox.Show(this, "Máy chủ sẽ tạm ngắt kết nối trong lúc khởi động lại. Cập nhật ngay?",
            "Cập nhật máy chủ", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        CloseReminderNotice();
        installingUpdate = true;
        SetUpdatingControls(false);
        string? staged = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        downloadCancellation = timeout;
        DownloadProgress.Value = 0;
        DownloadProgress.Visibility = Visibility.Visible;
        InstallUpdateButton.IsEnabled = UpdateNotice.IsEnabled = false;
        CheckUpdateButton.Content = "Hủy tải";
        UpdateStatus.Text = $"Đang tải phiên bản {release.Version}…";
        var progress = new Progress<int>(percent =>
        {
            DownloadProgress.Value = percent;
            if (installingUpdate) UpdateStatus.Text = percent == 100 ? "Đang kiểm tra tệp tải về…" : $"Đang tải phiên bản {release.Version} · {percent}%";
        });
        try
        {
            staged = await AppUpdates.Default.DownloadAsync(release, Path.GetDirectoryName(executable)!, progress, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            // Never restart under an open editor, dialog, or asynchronous import.
            if (!IsEnabled || OwnedWindows.Count != 0 || importsInProgress != 0 || seedingCloud || backupBusy)
                throw new InvalidOperationException("Hãy đóng cửa sổ phụ và giữ mục Dữ liệu mở khi cập nhật.");
            AppUpdates.ReplaceAndLaunch(executable, staged, AppUpdates.Restart);
            staged = null;
            installingUpdate = false;
            ExitApplication();
        }
        catch (OperationCanceledException) { UpdateStatus.Text = "Đã dừng tải. Phiên bản hiện tại vẫn được giữ nguyên."; }
        catch (UnauthorizedAccessException) { UpdateStatus.Text = "Không có quyền ghi. Chuyển tệp ứng dụng sang thư mục bạn có thể ghi rồi thử lại."; }
        catch (Exception error)
        {
            UpdateStatus.Text = error is InvalidDataException or InvalidOperationException ? error.Message :
                "Chưa cập nhật được. Kiểm tra mạng, dung lượng và quyền ghi vào thư mục ứng dụng.";
        }
        finally
        {
            if (staged is not null)
            {
                try { File.Delete(staged); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            installingUpdate = false;
            downloadCancellation = null;
            SetUpdatingControls(true);
            if (!exiting && sharing is not null) UpdateSharingStatus();
            CheckUpdateButton.Content = "Kiểm tra cập nhật";
            DownloadProgress.Visibility = Visibility.Collapsed;
            InstallUpdateButton.IsEnabled = UpdateNotice.IsEnabled = true;
        }
    }
}
