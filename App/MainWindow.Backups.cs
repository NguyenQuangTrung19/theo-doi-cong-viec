using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace DangUy;

public partial class MainWindow
{
    private static readonly string RecoveryFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DangUy", "TheoDoiCongViec", "Ban-du-phong");
    private const string BackupFilter = "Bản sao dữ liệu (*.db)|*.db";
    private bool backupBusy;

    private bool ReadyForMaintenance()
    {
        if (backupBusy || installingUpdate) return false;
        if (importsInProgress == 0 && !seedingCloud && !refreshingShared) return true;
        MessageBox.Show(this, "Đang xử lý dữ liệu. Vui lòng thử lại khi đã hoàn tất.", Title);
        return false;
    }

    private async void MakeBackup(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin || !ReadyForMaintenance()) return;
        var dialog = new SaveFileDialog { Title = "Tải bản sao lưu", Filter = BackupFilter,
            FileName = $"Sao-luu-cong-viec-{DateTime.Now:yyyy-MM-dd-HHmmss}.db" };
        if (dialog.ShowDialog(this) != true || !IsAdmin || !ReadyForMaintenance()) return;
        var remote = sharing?.Remote;
        SetBackupBusy(true);
        BackupStatus.Text = "Đang lấy toàn bộ dữ liệu…";
        try
        {
            var data = await Task.Run(async () =>
            {
                localStore.CheckBackupDestination(dialog.FileName);
                var current = remote is null ? localStore.ReadBackup() : localStore.WithDeviceSettings(await remote.ExportBackupAsync());
                current.SaveFile(dialog.FileName);
                return current;
            });
            BackupStatus.Text = $"Đã lưu {data.Counts} và dữ liệu liên quan vào {dialog.FileName}.";
        }
        catch (Exception error)
        {
            BackupStatus.Text = "Chưa lưu được bản sao.";
            ReportFailure("Tải bản sao lưu", error);
        }
        finally { SetBackupBusy(false); }
    }

    private async void RestoreBackup(object sender, RoutedEventArgs e)
    {
        if (!IsAdmin || !ReadyForMaintenance()) return;
        var dialog = new OpenFileDialog { Title = "Nhập bản sao lưu", Filter = BackupFilter };
        if (dialog.ShowDialog(this) != true || !ReadyForMaintenance() || !IsAdmin) return;
        var remote = sharing?.Remote;
        SetBackupBusy(true);
        BackupStatus.Text = "Đang kiểm tra bản sao lưu…";
        try
        {
            var incoming = await Task.Run(() => new WorkStore(dialog.FileName).ReadBackup());
            var previous = remote is null ? await Task.Run(localStore.ReadBackup) : await remote.ExportBackupAsync();
            var warning = remote is not null || sharing?.Hosting == true ? "Thay đổi áp dụng cho tất cả người dùng chung.\n" : "";
            var message = $"{BackupScope.Text}\nHiện có {previous.Counts}.\n\nTệp {dialog.SafeFileName}\n" +
                $"Có {incoming.Counts} và {incoming.History.Length} dòng lịch sử.\n\n" +
                $"Ứng dụng sẽ lưu bản dự phòng rồi thay toàn bộ dữ liệu hiện tại bằng bản sao này. {warning}" +
                "Tài khoản và quyền truy cập vẫn giữ nguyên.\n\nTiếp tục khôi phục?";
            if (MessageBox.Show(this, message, "Xác nhận nhập bản sao lưu", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                BackupStatus.Text = "Đã hủy nhập. Dữ liệu vẫn giữ nguyên.";
                return;
            }

            BackupStatus.Text = "Đang lưu bản dự phòng và khôi phục dữ liệu…";
            var safety = Path.Combine(RecoveryFolder, $"Truoc-khoi-phuc-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.db");
            await Task.Run(async () =>
            {
                Directory.CreateDirectory(RecoveryFolder);
                (remote is null ? previous : localStore.WithDeviceSettings(previous)).SaveFile(safety);
                if (remote is null) localStore.ReplaceData(incoming, previous.Revision, restore: true);
                else
                {
                    await remote.RestoreBackupAsync(incoming, previous.Revision);
                    localStore.ApplyDeviceSettings(incoming);
                }
            });

            updating = true;
            CloseReminderNotice();
            var app = (App)Application.Current;
            app.ApplyDarkMode(localStore.GetSetting(DarkModeSetting) == "on");
            UpdateAppearanceButton(app.IsDarkMode);
            LoadReminderSettings();
            ClearFilters(this, new RoutedEventArgs());
            SetPetitionDates(null);
            PetitionSearch.Clear();
            PetitionCategoryFilter.SelectedIndex = PetitionStatusBox.SelectedIndex = 0;
            ClearSubmissionFilters(this, new RoutedEventArgs());
            RefreshSharedLists();
            BackupStatus.Text = $"Đã khôi phục {incoming.Counts}. Bản cũ được lưu trong thư mục dự phòng.";
        }
        catch (Exception error)
        {
            BackupStatus.Text = "Không thể hoàn tất khôi phục. Kiểm tra dữ liệu và bản dự phòng trước khi thử lại.";
            if (error is Microsoft.Data.Sqlite.SqliteException or System.Text.Json.JsonException or InvalidDataException)
                MessageBox.Show(this, "Tệp không hợp lệ, bị hỏng hoặc đang bị khóa. Hãy kiểm tra lại bản sao lưu.",
                    "Nhập bản sao lưu", MessageBoxButton.OK, MessageBoxImage.Warning);
            else ReportFailure("Nhập bản sao lưu", error);
        }
        finally { updating = false; SetBackupBusy(false); }
    }

    private void SetBackupBusy(bool value)
    {
        backupBusy = value;
        WorkspaceRoot.IsEnabled = !value;
        RecoveryButton.Visibility = VisibleIf(Directory.Exists(RecoveryFolder));
    }

    private void OpenRecoveryFolder(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(RecoveryFolder) { UseShellExecute = true }); }
        catch (Exception error) { ReportFailure("Mở thư mục dự phòng", error); }
    }
}
