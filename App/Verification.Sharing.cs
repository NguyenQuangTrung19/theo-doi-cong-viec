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
    private const string TestAccountPassword = "Mat-khau-thu-nghiem!";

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

            var submission = new Submission { Content = "Nội dung trình dùng chung", StandingResult = "Đã họp" };
            first.Store.SaveSubmission(submission, null);
            await second.Remote!.RefreshAsync();
            Require(second.Store.LoadSubmissions().Single() == submission, "submissions reach the other client");
            var changed = submission with { Status = "Đã duyệt" };
            second.Store.SaveSubmission(changed, submission);
            await ExpectSharingFailure(() => Task.Run(() => first.Store.DeleteSubmissions([submission])), "đã được thay đổi");
            Require(second.Store.DeleteSubmissions([changed]) == 1 && second.Store.HasDeletedSubmissions() &&
                second.Store.UndoSubmissionDeletion() == 1, "remote submission delete and undo");

            var backup = await second.Remote.ExportBackupAsync();
            first.Store.DeleteSubmissions([changed]);
            var current = await second.Remote.ExportBackupAsync();
            await second.Remote.RestoreBackupAsync(backup, current.Revision);
            Require(second.Store.LoadSubmissions().Single() == changed && host.Local.LoadSubmissions().Single() == changed,
                "admin can download and restore a VPN backup");

            var edited = task with { Title = "Cập nhật trên máy thứ nhất" };
            first.Store.Save(edited, task);
            first.Store.Save(edited, task);
            await ExpectSharingFailure(() => Task.Run(() => second.Store.Save(task with { Title = "Bản cũ" }, task)), "đã được thay đổi");
            await ExpectSharingFailure(() => Task.Run(() => second.Store.DeleteWork([task])), "đã được thay đổi");
            await second.Remote!.RefreshAsync();
            Require(second.Store.Load().Single() == edited && second.Store.History(task.Id).Count == 2,
                "stale edits cannot overwrite newer data and retries do not duplicate history");
            var previous = second.Store.LoadPetitions().Single();
            var completedOn = WorkItem.Today;
            second.Store.SavePetition(previous with { Steps = [new() { CompletedOn = completedOn }] }, previous);
            await ExpectSharingFailure(() => Task.Run(() => first.Store.SavePetition(petition with { Content = "Bản cũ" }, petition)), "đã được thay đổi");
            Require(host.Local.LoadPetitions().Single() is { IsCompleted: true } saved && saved.Steps.Single().CompletedOn == completedOn,
                "petition edits and their completion dates reach the host");

            var another = new WorkItem { Title = "Nhiệm vụ thứ hai", SourceKey = "shared-test-2" };
            Require(second.Store.Import([another]) == 1 && second.Store.Import([another with { Id = Guid.NewGuid().ToString("N") }]) == 0,
                "remote Excel import deduplicates rows");
            Require(first.Store.DeleteWork([edited]) == 1 && first.Store.HasDeletedWork(), "remote client can undo its own delete batch");
            await second.Remote.RefreshAsync();
            Require(!second.Store.HasDeletedWork() && second.Store.DeleteWork([another]) == 1, "a second client can delete independently");
            await ExpectSharingFailure(() => Task.Run(first.Store.UndoWorkDeletion), "đợt xóa mới hơn");
            Require(second.Store.UndoWorkDeletion() == 1 && host.Local.Load().Single() == another, "remote undo preserves the correct batch");
            var firstCatalog = new SelectionCatalog(first.Store);
            firstCatalog.Apply(SelectionList.WorkCategory, [], ["Nhóm dùng chung"]);
            firstCatalog.Apply(SelectionList.SubmissionAgency, [], ["Văn phòng"]);
            firstCatalog.Apply(SelectionList.SubmissionStatus, [], ["Chờ họp"]);
            await second.Remote.RefreshAsync();
            var secondCatalog = new SelectionCatalog(second.Store);
            Require(secondCatalog.Options(SelectionList.WorkCategory, []).Contains("Nhóm dùng chung") &&
                secondCatalog.Options(SelectionList.SubmissionAgency, []).Contains("Văn phòng") &&
                secondCatalog.Options(SelectionList.SubmissionStatus, []).Contains("Chờ họp"),
                "selection options are shared");

            const string username = "chuyen-vien";
            await host.AddUserAsync("Chuyên viên thử nghiệm", username, TestAccountPassword);
            await ExpectSharingFailure(() => host.AddUserAsync("Trùng tên", "CHUYEN-VIEN", "Mot-mat-khau-khac!"), SharedAccounts.DuplicateUsername);
            var endpoint = ShareEndpoint.Parse(host.MemberEndpoint.Encode());
            await ExpectSharingFailure(() => SharedAccounts.SignInAsync(endpoint, username, "Mat-khau-khong-dung!"), SharedAccounts.InvalidLogin);
            var member = (await host.ListMembersAsync()).Single();
            var account = await SharedAccounts.SignInAsync(endpoint, "CHUYEN-VIEN", TestAccountPassword);
            using var specialist = new RemoteWorkStore(account, Guid.NewGuid());
            await specialist.RefreshAsync();
            Require(specialist.Role == ShareRole.Specialist && specialist.Load().Single() == another,
                "a VPN username and password authenticate as a specialist");
            await ExpectSharingFailure(() => specialist.PromoteMemberAsync(member.Id), SharedAccess.Denied);
            await ExpectSharingFailure(() => Task.Run(() => specialist.Save(new WorkItem { Title = "Thêm" }, null)), SharedAccess.Denied);
            await ExpectSharingFailure(() => Task.Run(() => specialist.DeleteWork([another])), SharedAccess.Denied);
            await ExpectSharingFailure(() => specialist.ExportBackupAsync(), SharedAccess.Denied);
            await ExpectSharingFailure(() => specialist.RestoreBackupAsync(backup, current.Revision), SharedAccess.Denied);
            Require(specialist.LoadSubmissions().Single() == changed, "specialists can view submissions");
            await ExpectSharingFailure(() => Task.Run(() => specialist.SaveSubmission(submission, changed)), SharedAccess.Denied);
            await ExpectSharingFailure(() => Task.Run(() => specialist.SavePetition(petition, petition)), SharedAccess.Denied);
            await ExpectSharingFailure(() => Task.Run(() => specialist.Save(another with { Title = "Đổi tên" }, another)), SharedAccess.Denied);
            var progress = another with { Completed = WorkItem.Today, DueNote = "Hạn", Result = "Kết quả", Description = "Yêu cầu và ghi chú" };
            specialist.Save(progress, another);
            Require(host.Local.Load().Single() == progress, "the VPN server saves only the specialist progress fields");
            await host.PromoteMemberAsync(member.Id);
            await specialist.RefreshAsync();
            Require(specialist.Role == ShareRole.Admin, "the same VPN account receives the new admin role after refresh");
            specialist.Save(progress with { Title = "Cập nhật bởi Admin mới" }, progress);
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
        Require((await restartedHost.ListMembersAsync()).Single().Role == ShareRole.Admin, "member roles survive a VPN host restart");
    }

    private static void VerifySharingUi(string output)
    {
        var host = new SharingSession(Path.Combine(output, $"host-ui-{Guid.NewGuid():N}"));
        var client = new SharingSession(Path.Combine(output, $"client-ui-{Guid.NewGuid():N}"));
        try
        {
            host.Local.Save(new WorkItem { Title = "Nhiệm vụ trên máy chủ" }, null);
            Task.Run(() => host.HostAsync(IPAddress.Loopback, ShareTestPort())).GetAwaiter().GetResult();
            Task.Run(async () =>
            {
                await host.AddUserAsync("Admin giao diện", "admin-ui", TestAccountPassword);
                await host.PromoteMemberAsync((await host.ListMembersAsync()).Single().Id);
            }).GetAwaiter().GetResult();
            var window = new MainWindow(client.Local, verification: true, sharing: client)
                { WindowState = WindowState.Normal, Width = 1200, Height = 780 };
            window.Show();
            window.DataNav.IsChecked = true;
            Require(!window.RefreshHeaderButton.IsVisible, "the refresh shortcut is hidden for local data");
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = window.OwnedWindows.OfType<SharingDialog>().Single();
                dialog.ModeBox.SelectedIndex = 2;
                dialog.ServerBox.Text = host.MemberEndpoint.Encode();
                dialog.UsernameBox.Text = "admin-ui";
                CaptureWindow(dialog, Path.Combine(output, "sharing-dialog.png"));
                dialog.PasswordField.Password = TestAccountPassword;
                dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            window.SharingSettingsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(client.Remote?.HasSnapshot == true && window.SourceStatus.Text == "Dữ liệu dùng chung" &&
                window.WorkGrid.Items.Count == 1 && window.BackupCard.IsVisible && window.RefreshSharedButton.IsVisible,
                "a user can join the shared database through the Data page");
            CaptureWindow(window, Path.Combine(output, "sharing-connected.png"));

            window.PetitionsNav.IsChecked = true;
            PickFilter(window.StatusBox, "Hoàn thành trễ");
            PickFilter(window.PetitionStatusBox, "Hoàn thành trễ");
            var completed = WorkItem.Today;
            host.Local.Save(new WorkItem { Title = "Nhiệm vụ vừa thêm trên máy chủ", Category = "Nhóm phối hợp mới",
                CustomStatus = "Đã đối chiếu", Due = completed.AddDays(-1), Completed = completed }, null);
            host.Local.SavePetition(new Petition { Content = "Hồ sơ vừa thêm trên máy chủ", Category = "Phân loại mới",
                ReceivedText = WorkItem.Format(completed.AddDays(-3)),
                Steps = [new() { DeadlineText = WorkItem.Format(completed.AddDays(-1)), CompletedOn = completed, Progress = "Đã thông báo kết quả" }] });
            Require(window.RefreshHeaderButton.IsVisible && window.WorkGrid.Items.Count == 0 && window.PetitionGrid.Items.Count == 0,
                "late filters remain empty before polling the new shared records");
            var refreshFrame = new DispatcherFrame();
            var refreshTimeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            refreshTimeout.Tick += (_, _) => refreshFrame.Continue = false;
            void StopAfterRefresh(object sender, DependencyPropertyChangedEventArgs args)
            {
                if (window.RefreshHeaderButton.IsEnabled) refreshFrame.Continue = false;
            }
            window.RefreshHeaderButton.IsEnabledChanged += StopAfterRefresh;
            window.RefreshHeaderButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!window.RefreshHeaderButton.IsEnabled)
            {
                refreshTimeout.Start();
                Dispatcher.PushFrame(refreshFrame);
                refreshTimeout.Stop();
            }
            window.RefreshHeaderButton.IsEnabledChanged -= StopAfterRefresh;
            Require(window.WorkGrid.Items.Count == 1 && window.PetitionGrid.Items.Count == 1 &&
                window.PetitionFooter.Text == "Đã làm mới dữ liệu.",
                "shared refresh immediately adds matching records to both active late filters");
            PickFilter(window.WorkCategoryFilter, "Nhóm phối hợp mới");
            PickFilter(window.StatusBox, "Đã đối chiếu");
            PickFilter(window.PetitionCategoryFilter, "Phân loại mới");
            PickFilter(window.PetitionStatusBox, "Đã thông báo kết quả");
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = window.OwnedWindows.OfType<DateFilterDialog>().Single();
                PickFilter(dialog.FieldBox, "Ngày hoàn thành");
                dialog.PeriodBox.SelectedIndex = (int)DatePeriod.Day;
                dialog.StartBox.SelectedDate = completed.ToDateTime(TimeOnly.MinValue);
                dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            window.PetitionDatesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var workReport = window.CreateStatisticsReport(ReportKind.Work, null);
            var petitionReport = window.CreateStatisticsReport(ReportKind.Petitions, null);
            Require(window.WorkGrid.Items.Count == 1 && window.PetitionGrid.Items.Count == 1 &&
                workReport.Entries.Length == 1 && workReport.Selection.Contains("Nhóm phối hợp mới") && workReport.Selection.Contains("Đã đối chiếu") &&
                petitionReport.Entries.Length == 1 && petitionReport.Selection.Contains("Phân loại mới") && petitionReport.Selection.Contains("Đã thông báo kết quả") &&
                petitionReport.Selection.Contains("Ngày hoàn thành") && window.PetitionDateSummary.IsVisible,
                "new category and progress choices combine with date filters and are reflected in reports");
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            CaptureWindow(window, Path.Combine(output, "sharing-refresh.png"));
            window.Close();

            ShareEndpoint? specialistEndpoint = null;
            var hostWindow = new MainWindow(host.Local, verification: true, sharing: host)
                { WindowState = WindowState.Normal, Width = 1200, Height = 780 };
            hostWindow.Show();
            hostWindow.DataNav.IsChecked = true;
            hostWindow.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            Require(hostWindow.ManageMembersButton.IsVisible, $"the host admin can open member management (hosting: {host.Hosting}, " +
                $"window: {hostWindow.IsVisible}, data page: {hostWindow.DataPage.Visibility}, button: {hostWindow.ManageMembersButton.Visibility})");
            hostWindow.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = hostWindow.OwnedWindows.OfType<MemberAccessDialog>().Single();
                var createRequested = false;
                var completion = new DispatcherFrame();
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                timeout.Tick += (_, _) => completion.Continue = false;
                void AddUserAndReadAddress(object sender, DependencyPropertyChangedEventArgs args)
                {
                    if (!dialog.AddUserButton.IsEnabled) return;
                    if (createRequested)
                    {
                        completion.Continue = false;
                        return;
                    }
                    createRequested = true;
                    dialog.Dispatcher.BeginInvoke(() =>
                    {
                        dialog.MemberName.Text = "Chuyên viên giao diện";
                        dialog.MemberUsername.Text = "chuyen-vien-ui";
                        dialog.MemberPassword.Password = TestAccountPassword;
                        dialog.AddUserButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    });
                }
                dialog.AddUserButton.IsEnabledChanged += AddUserAndReadAddress;
                if (dialog.AddUserButton.IsEnabled) AddUserAndReadAddress(dialog, default);
                timeout.Start();
                Dispatcher.PushFrame(completion);
                timeout.Stop();
                dialog.AddUserButton.IsEnabledChanged -= AddUserAndReadAddress;
                Require(dialog.MemberPassword.Password.Length == 0 && dialog.MemberList.Items.Count == 2, "adding a user clears the password and lists the new specialist");
                dialog.MemberList.SelectedItem = dialog.MemberList.Items.OfType<ShareMember>().Single(member => member.Username == "chuyen-vien-ui");
                Require(dialog.PromoteButton.IsEnabled, "selecting a specialist enables the admin promotion action");
                specialistEndpoint = ShareEndpoint.Parse(dialog.ServerAddress.Text);
                dialog.Close();
            }));
            hostWindow.ManageMembersButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            hostWindow.Close();
            Require(specialistEndpoint is not null, "member management supplies a valid server address");
            Task.Run(() => client.SignInAsync(specialistEndpoint!, "chuyen-vien-ui", TestAccountPassword)).GetAwaiter().GetResult();
            host.Local.SaveSubmission(new Submission { Content = "Trình kế hoạch", StandingResult = "Đang xem xét" }, null);
            Task.Run(() => client.Remote!.RefreshAsync()).GetAwaiter().GetResult();
            var specialistWindow = new MainWindow(client.Local, verification: true, sharing: client)
                { WindowState = WindowState.Normal, Width = 1200, Height = 780 };
            specialistWindow.Show();
            specialistWindow.TasksNav.IsChecked = true;
            Require(!specialistWindow.NewButton.IsVisible && !specialistWindow.WorkDeleteButton.IsVisible && !specialistWindow.TaskDocumentButton.IsVisible &&
                specialistWindow.SharingRoleText.Text == "chuyen-vien-ui · Vai trò: Chuyên viên" && specialistWindow.ManageMembersButton.Visibility == Visibility.Collapsed,
                "the specialist window hides write and member management actions reserved for admins");
            specialistWindow.WorkGrid.SelectedIndex = 0;
            specialistWindow.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var editor = specialistWindow.OwnedWindows.OfType<WorkEditor>().Single();
                Require(!editor.ReadDocumentButton.IsVisible && editor.TitleBox.IsReadOnly && editor.DueBox.IsReadOnly && editor.DoneNoteBox.IsReadOnly && !editor.StateBox.IsEnabled &&
                    !editor.DoneBox.IsReadOnly && !editor.DueNoteBox.IsReadOnly && !editor.ResultBox.IsReadOnly && !editor.DescriptionBox.IsReadOnly &&
                    editor.SaveButton.IsVisible && !editor.DeleteButton.IsVisible, "the specialist work editor exposes only the requested fields");
                editor.Close();
            }));
            specialistWindow.EditButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            specialistWindow.PetitionsNav.IsChecked = true;
            specialistWindow.PetitionGrid.SelectedIndex = 0;
            specialistWindow.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var editor = specialistWindow.OwnedWindows.OfType<PetitionEditor>().Single();
                Require(editor.ContentBox.IsReadOnly && editor.CompletedOnBox.IsReadOnly && editor.SaveButton.Visibility == Visibility.Collapsed &&
                    editor.AddStepButton.Visibility == Visibility.Collapsed, "a specialist can open a petition in read-only mode");
                editor.Close();
            }));
            specialistWindow.PetitionOpenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            specialistWindow.SubmissionsNav.IsChecked = true;
            Require(!specialistWindow.NewButton.IsVisible && !specialistWindow.SubmissionImportButton.IsVisible &&
                !specialistWindow.SubmissionDeleteButton.IsVisible, "specialists have no submission write actions");
            specialistWindow.SubmissionGrid.SelectedIndex = 0;
            specialistWindow.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var editor = specialistWindow.OwnedWindows.OfType<SubmissionEditor>().Single();
                Require(editor.ContentBox.IsReadOnly && editor.StandingBox.IsReadOnly && !editor.AgencyBox.IsEnabled &&
                    !editor.EditAgenciesButton.IsVisible && !editor.EditStatusesButton.IsVisible &&
                    !editor.SaveButton.IsVisible && !editor.DeleteButton.IsVisible, "specialists can only read submissions");
                editor.Close();
            }));
            specialistWindow.SubmissionOpenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            specialistWindow.DataNav.IsChecked = true;
            specialistWindow.SignOutButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(client.Remote is null && client.Client is null && client.LastServer == specialistEndpoint &&
                specialistWindow.SignInNavButton.Visibility == Visibility.Visible && specialistWindow.WorkGrid.Items.Count == 0,
                "signing out clears the workspace credentials and closes shared data");
            specialistWindow.Close();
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
