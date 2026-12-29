using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace DangUy;

internal static partial class Verification
{
    private static void VerifyMaintenance(string output)
    {
        var path = Path.Combine(output, $"maintenance-{Guid.NewGuid():N}.db");
        var store = new WorkStore(path);
        store.Initialize();
        var task = new WorkItem { Title = "Nhiệm vụ kiểm tra", SourceKey = "source" };
        store.Save(task, null);
        var deleted = new WorkItem { Title = "Đã xóa" };
        store.Save(deleted, null);
        store.DeleteWork([deleted]);
        var petition = new Petition { Content = "Đơn thư", Steps = [new() { Note = "Bước 1" }, new() { Progress = "Đã xử lý" }] };
        store.SavePetition(petition);
        store.SaveSubmission(new Submission { Content = "Nội dung trình", ExecutiveCommitteeResult = "Đã họp" }, null);
        new SelectionCatalog(store).Apply(SelectionList.OfficeOwner, [], ["Tổ tổng hợp"]);
        store.SetSetting("dark-mode", "on");
        store.SetSetting("notifications", "off");
        var data = store.ReadBackup();
        var copy = Path.Combine(output, "full-backup.db");
        var preferences = new WorkStore(Path.Combine(output, $"preferences-{Guid.NewGuid():N}.db"));
        preferences.Initialize();
        preferences.SetSetting("notifications", "on");
        var portable = preferences.WithDeviceSettings(data);
        portable.SaveFile(copy);
        Require(new WorkStore(copy).ReadBackup().Revision == portable.Revision,
            "a shared export uses device settings without changing the workspace");
        data.SaveFile(copy);
        var read = new WorkStore(copy).ReadBackup();
        Require(read.Revision == data.Revision && read.Work.Single() == task && read.Petitions.Single().Steps.SequenceEqual(petition.Steps)
            && read.Submissions.Single().ExecutiveCommitteeResult == "Đã họp" && read.History.Length == 1 &&
            read.DeletedHistory.Length == 1 && read.Settings["notifications"] == "off" && read.Settings["dark-mode"] == "on",
            "a portable backup includes all registers, active and deleted history, preferences and steps");

        store.SetSetting("notifications", "on");
        try { store.ReplaceData(read, data.Revision, restore: true); throw new Exception("stale import was accepted"); }
        catch (InvalidOperationException error) when (error.Message == BackupData.Conflict) { }
        Require(store.GetSetting("notifications") == "on", "conflicting restore changes nothing");
        try { store.ReplaceData(read with { Work = [task, task] }); throw new Exception("duplicate rows were accepted"); }
        catch (SqliteException) { }
        Require(store.GetSetting("notifications") == "on" && store.Load().Single() == task, "failed replacement rolls back all tables");
        store.ReplaceData(read, store.ReadBackup().Revision, restore: true);
        Require(store.UndoWorkDeletion() == 1 && store.History(deleted.Id).Count == 1 &&
            new SelectionCatalog(store).Options(SelectionList.OfficeOwner, []).Contains("Tổ tổng hợp"),
            "restored deletion batch, history and custom options are available");
        using (var connection = new SqliteConnection($"Data Source={copy};Pooling=False"))
        {
            connection.Open();
            using var damaged = connection.CreateCommand();
            damaged.CommandText = "UPDATE work_items SET payload = 'broken'";
            damaged.ExecuteNonQuery();
        }
        try { store.Restore(copy); throw new Exception("bad payload was installed"); }
        catch (JsonException) { }
        Require(store.Load().Count == 2 && store.GetSetting("notifications") == "off", "corrupt backup did not overwrite data");

        store.SetSetting("dark-mode", "off");
        var window = new MainWindow(store, verification: true) { WindowState = WindowState.Normal, Width = 1130, Height = 800 };
        window.Show();
        window.DataNav.IsChecked = true;
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Require(window.BackupButton.IsVisible && window.RestoreBackupButton.IsVisible && window.CheckUpdateButton.IsVisible,
            "data page includes both directions and update check");
        CaptureWindow(window, Path.Combine(output, "backup-ui.png"));
        window.ShowRelease(new AppRelease(new Version(2, 0, 0), 101000000, new string('0', 64)));
        Require(window.UpdateNotice.IsVisible && window.InstallUpdateButton.IsVisible, "new version displays the install action");
        CaptureWindow(window, Path.Combine(output, "update-ui.png"));
        window.Close();
        Task.Run(() => VerifyUpdates(output)).GetAwaiter().GetResult();
    }

    private sealed class ReleaseFixture : HttpMessageHandler
    {
        internal string Version = "99.1.0";
        internal string Digest = new string('0', 64);
        internal bool RedirectOffSite;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/latest"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
                    { Headers = { Location = new Uri(uri, $"tag/v{Version}") } });
            if (RedirectOffSite)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
                    { Headers = { Location = new Uri("https://example.org/other") } });
            HttpContent result = uri.AbsolutePath.EndsWith(".json") ?
                new StringContent(JsonSerializer.Serialize(new { Version, Size = 3, Sha256 = Digest })) : new ByteArrayContent([1, 2, 3]);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = result });
        }
    }

    private static async Task VerifyUpdates(string output)
    {
        var response = new ReleaseFixture();
        using var http = new HttpClient(response);
        var api = new AppUpdates(http);
        var update = await api.CheckAsync() ?? throw new Exception("did not detect an update");
        Require(update.Version == new Version(99, 1, 0), "release version parsed");
        try { await api.DownloadAsync(update, output, new Progress<int>(), default); throw new Exception("bad digest was accepted"); }
        catch (InvalidDataException e) when (e.Message.Contains("SHA-256")) { }
        response.Digest = Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2, 3 }));
        try { await api.DownloadAsync((await api.CheckAsync())!, output, new Progress<int>(), default); throw new Exception("wrong product was accepted"); }
        catch (InvalidDataException e) when (e.Message.Contains("phiên bản")) { }
        response.RedirectOffSite = true;
        try { await api.CheckAsync(); throw new Exception("foreign redirect was accepted"); }
        catch (InvalidDataException) { }
        response.Version = AppUpdates.Current.ToString();
        Require(await api.CheckAsync() is null, "ignore current release");
        response.Version = "1.0.0";
        Require(await api.CheckAsync() is null, "do not downgrade");

        string installed = Path.Combine(output, "installed.test"), next = Path.Combine(output, "next.test");
        File.WriteAllText(installed, "original");
        File.WriteAllText(next, "new");
        try { AppUpdates.ReplaceAndLaunch(installed, next, _ => throw new IOException("test launch failure")); }
        catch (IOException e) when (e.Message == "test launch failure") { }
        Require(File.ReadAllText(installed) == "original", "a failed launch restores the previous executable");
        AppUpdates.ReplaceAndLaunch(installed, next, path => Require(File.ReadAllText(path) == "new", "new image selected for restart"));
        Require(File.ReadAllText(installed + ".previous") == "original", "previous image retained");
        if (Environment.ProcessPath is { } exe && Path.GetFileNameWithoutExtension(exe).StartsWith("TheoDoiCongViec"))
        {
            await using var file = File.OpenRead(exe);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(file));
            await AppUpdates.VerifyFileAsync(exe, new AppRelease(AppUpdates.Current, file.Length, digest), default);
        }
    }
}
