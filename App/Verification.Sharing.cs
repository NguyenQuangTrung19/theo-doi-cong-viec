using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DangUy;

internal static partial class Verification
{
    private static async Task VerifySharedData(string output)
    {
        var address = IPAddress.Loopback;
        var port = ShareTestPort();
        var hostFolder = Path.Combine(output, $"host-{Guid.NewGuid():N}");
        var firstFolder = Path.Combine(output, $"client-{Guid.NewGuid():N}");
        var task = new WorkItem { Title = "Nhiệm vụ dùng chung" };
        var petition = new Petition { Content = "Đơn thư dùng chung", Steps = [new() { Progress = "Đang xác minh" }] };
        await using var first = new SharingSession(firstFolder);
        await using var second = new SharingSession(Path.Combine(output, $"client-{Guid.NewGuid():N}"));
        await using (var host = new SharingSession(hostFolder))
        {
            host.Local.Save(task, null);
            host.Local.SavePetition(petition);
            await host.HostAsync(address, port);
            var invite = ShareInvite.Parse(host.Host!.Invite.Encode());
            using var unauthorized = new RemoteWorkStore(invite with { Key = new string('0', 64) }, Guid.NewGuid());
            using var wrongCertificate = new RemoteWorkStore(invite with { Fingerprint = new string('0', 64) }, Guid.NewGuid());
            await ExpectSharingFailure(unauthorized.RefreshAsync, "Mã kết nối");
            await ExpectSharingFailure(wrongCertificate.RefreshAsync, "Không kết nối");
            await Task.WhenAll(first.JoinAsync(invite), second.JoinAsync(invite));
            Require(first.Store.Load().Single() == task && second.Store.LoadPetitions().Single().Id == petition.Id &&
                first.Local.Load().Count == 0, "both devices see the original host database");

            var edited = task with { Title = "Cập nhật trên máy thứ nhất" };
            first.Store.Save(edited, task);
            first.Store.Save(edited, task);
            await ExpectSharingFailure(() => Task.Run(() => second.Store.Save(task with { Title = "Bản cũ" }, task)), "đã được thay đổi");
            await ExpectSharingFailure(() => Task.Run(() => second.Store.DeleteWork([task])), "đã được thay đổi");
            await second.Remote!.RefreshAsync();
            Require(second.Store.Load().Single() == edited && second.Store.History(task.Id).Count == 2,
                "stale edits cannot overwrite newer data and retries do not duplicate history");
            var previous = second.Store.LoadPetitions().Single();
            second.Store.SavePetition(previous with { Steps = [new() { Progress = "Đã giải quyết" }] }, previous);
            await ExpectSharingFailure(() => Task.Run(() => first.Store.SavePetition(petition with { Content = "Bản cũ" }, petition)), "đã được thay đổi");
            Require(host.Local.LoadPetitions().Single().IsCompleted, "petition edits and their processing steps reach the host");

            var another = new WorkItem { Title = "Nhiệm vụ thứ hai", SourceKey = "shared-test-2" };
            Require(second.Store.Import([another]) == 1 && second.Store.Import([another with { Id = Guid.NewGuid().ToString("N") }]) == 0,
                "remote Excel import deduplicates rows");
            Require(first.Store.DeleteWork([edited]) == 1 && first.Store.HasDeletedWork(), "remote client can undo its own delete batch");
            await second.Remote.RefreshAsync();
            Require(!second.Store.HasDeletedWork() && second.Store.DeleteWork([another]) == 1, "a second client can delete independently");
            await ExpectSharingFailure(() => Task.Run(first.Store.UndoWorkDeletion), "đợt xóa mới hơn");
            Require(second.Store.UndoWorkDeletion() == 1 && host.Local.Load().Single() == another, "remote undo preserves the correct batch");
            new SelectionCatalog(first.Store).Apply(SelectionList.WorkCategory, [], ["Nhóm dùng chung"]);
            await second.Remote.RefreshAsync();
            Require(new SelectionCatalog(second.Store).Options(SelectionList.WorkCategory, []).Contains("Nhóm dùng chung"),
                "selection options are shared");
        }

        await ExpectSharingFailure(first.Remote!.RefreshAsync, "Không kết nối");
        Require(first.Remote.HasSnapshot && first.Remote.ConnectionError is not null, "lost connection preserves the last snapshot");
        await using var restartedHost = new SharingSession(hostFolder);
        await restartedHost.StartAsync();
        await using var restartedClient = new SharingSession(firstFolder);
        await restartedClient.StartAsync();
        await restartedClient.Remote!.RefreshAsync();
        Require(restartedHost.Hosting && restartedClient.Store.Load().Count == 1 && restartedClient.Remote.ConnectionError is null,
            "the paired device reconnects after both programs restart");
    }

    private static void VerifySharingUi(string output)
    {
        var host = new SharingSession(Path.Combine(output, $"host-ui-{Guid.NewGuid():N}"));
        var client = new SharingSession(Path.Combine(output, $"client-ui-{Guid.NewGuid():N}"));
        try
        {
            host.Local.Save(new WorkItem { Title = "Nhiệm vụ trên máy chủ" }, null);
            Task.Run(() => host.HostAsync(IPAddress.Loopback, ShareTestPort())).GetAwaiter().GetResult();
            var window = new MainWindow(client.Local, verification: true, sharing: client)
                { WindowState = WindowState.Normal, Width = 1200, Height = 780 };
            window.Show();
            window.DataNav.IsChecked = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = window.OwnedWindows.OfType<SharingDialog>().Single();
                dialog.ModeBox.SelectedIndex = 2;
                dialog.InviteBox.Password = host.Host!.Invite.Encode();
                CaptureWindow(dialog, Path.Combine(output, "sharing-dialog.png"));
                dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            window.SharingSettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(client.Remote?.HasSnapshot == true && window.SourceStatus.Text == "Dữ liệu dùng chung" &&
                window.WorkGrid.Items.Count == 1 && !window.BackupCard.IsVisible,
                "a user can join the shared database through the Data page");
            CaptureWindow(window, Path.Combine(output, "sharing-connected.png"));
            window.Close();
        }
        finally
        {
            client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static int ShareTestPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task ExpectSharingFailure(Func<Task> action, string message)
    {
        try { await action(); }
        catch (InvalidOperationException error) when (error.Message.Contains(message, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"Verification failed: expected shared data error containing '{message}'.");
    }
}
