using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace DangUy;

internal static partial class Verification
{
    private static async Task VerifyCloudData(string output)
    {
        var endpoint = new Uri("http://127.0.0.1:48731/v1/database");
        var invite = new ShareInvite("danguy-test.example.workers.dev", 443, "", new string('a', 64), new string('b', 64));
        Require(ShareInvite.Parse(invite.Encode()) == invite, "Cloudflare code preserves both distinct keys");
        try
        {
            ShareInvite.Parse((invite with { Address = "evil.workers.dev.example.com" }).Encode());
            throw new Exception("Cloudflare code must reject lookalike domains.");
        }
        catch (InvalidOperationException) { }

        CloudWorkStore Connect(Guid device, ShareInvite? code = null) => new(code ?? invite, device,
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = endpoint });

        var source = new WorkStore(Path.Combine(output, $"cloud-seed-{Guid.NewGuid():N}.db"));
        source.Initialize();
        var task = new WorkItem { Title = "Nhiệm vụ Cloudflare đã mã hóa", CustomScope = "Phối hợp", CustomOrigin = "Tổ công tác", CustomStatus = "Chờ ý kiến" };
        // Force the encrypted database across several D1 rows.
        var caseFile = new Petition { Content = "Hồ sơ thử", Steps = [new() { Note = new string('x', 1_100_000), CompletedOn = WorkItem.Today }] };
        source.Save(task, null);
        source.SavePetition(caseFile);
        var submission = new Submission { Content = "Nội dung trình thử", StandingCommitteeResult = "Đồng ý" };
        source.SaveSubmission(submission, null);
        var deviceA = Guid.NewGuid();
        using (var invalid = Connect(Guid.NewGuid(), invite with { Key = new string('c', 64) }))
            await ExpectSharingFailure(invalid.RefreshAsync, "không còn hợp lệ");
        using var deviceB = Connect(Guid.NewGuid());

        using (var first = Connect(deviceA))
        {
            await first.RefreshAsync();
            Require(first.CanSeed && first.SupportsAccounts, "an empty Cloudflare database can receive existing records and advertise account support");
            await first.SeedAsync(source);
            new SelectionCatalog(first).Apply(SelectionList.WorkStatus, [], ["Chờ ý kiến"]);
            await deviceB.RefreshAsync();
            Require(deviceB.LoadSubmissions().Single() == submission, "cloud submissions sync");
            Require(deviceB.Load().Single() == task && deviceB.LoadPetitions().Single().Steps.SequenceEqual(caseFile.Steps) &&
                deviceB.History(task.Id).Count == 1 && new SelectionCatalog(deviceB).Options(SelectionList.WorkStatus, []).Contains("Chờ ý kiến"),
                "migration preserves tasks with custom fields, long petition data, history, and shared options");
        }

        // There is no running instance for device A now.
        var fromB = task with { Result = "Lưu khi máy A tắt" };
        deviceB.Save(fromB, task);
        using (var first = Connect(deviceA))
        {
            await first.RefreshAsync();
            Require(first.Load().Single() == fromB && first.History(task.Id).Count == 2, "B saves while A is closed");
            await ExpectSharingFailure(() => Task.Run(() => first.Save(task with { Title = "Dữ liệu cũ" }, task)), "đã được thay đổi");
            await ExpectSharingFailure(() => first.SeedAsync(source), "đã có dữ liệu");
            await Task.WhenAll(
                Task.Run(() => first.Save(new WorkItem { Title = "Máy A" }, null)),
                Task.Run(() => deviceB.Save(new WorkItem { Title = "Máy B" }, null)));
            await first.RefreshAsync();
            Require(first.Load().Count == 3, "concurrent saves to different tasks preserve both");
        }

        using (var invalid = Connect(Guid.NewGuid(), invite with { DataKey = new string('d', 64) }))
            await ExpectSharingFailure(invalid.RefreshAsync, "Chưa đọc được dữ liệu");
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = endpoint };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", invite.Key);
        using var download = await http.GetAsync(endpoint);
        var opaque = Convert.FromBase64String(await download.Content.ReadAsStringAsync());
        Require(download.StatusCode == HttpStatusCode.OK && !opaque.AsSpan().StartsWith("SQLite format 3"u8),
            "the Worker receives encrypted bytes");
        using var conditional = new HttpRequestMessage(HttpMethod.Get, endpoint);
        conditional.Headers.IfNoneMatch.Add(download.Headers.ETag!);
        using var unchanged = await http.SendAsync(conditional);
        Require(unchanged.StatusCode == HttpStatusCode.NotModified, "unchanged versions are not downloaded again");

        var backup = Path.Combine(output, "cloud-backup.db");
        await deviceB.BackupAsync(backup);
        var restored = new WorkStore(Path.Combine(output, $"cloud-restored-{Guid.NewGuid():N}.db"));
        restored.Restore(backup);
        Require(restored.Load().Count == 3 && restored.LoadPetitions().Single().Id == caseFile.Id &&
            restored.History(task.Id).Any(line => line.Contains("Cập nhật")), "the cloud backup restores into the normal app");

        const string username = "chuyen-vien";
        var member = await SharedAccounts.CreateAsync(invite, "Chuyên viên Cloudflare", username, TestAccountPassword);
        await deviceB.AddMemberAsync(member);
        Require((await deviceB.ListMembersAsync()).Single(entry => entry.Id == member.Id) is { Role: ShareRole.Specialist, Username: username },
            "admin creates an individual Cloudflare specialist account");
        var duplicate = await SharedAccounts.CreateAsync(invite, "Tên trùng", username, "Mat-khau-thu-nghiem-khac!");
        await ExpectSharingFailure(() => deviceB.AddMemberAsync(duplicate), SharedAccounts.DuplicateUsername);
        var serverAddress = ShareEndpoint.Parse(ShareEndpoint.From(invite).Encode());
        await ExpectSharingFailure(() => SharedAccounts.SignInAsync(serverAddress, username, "Mat-khau-khong-dung!", http), SharedAccounts.InvalidLogin);
        var specialistInvite = await SharedAccounts.SignInAsync(serverAddress, username, TestAccountPassword, http);
        Require(specialistInvite.DataKey == invite.DataKey!.ToUpperInvariant() && member.EncryptedDataKey != invite.DataKey,
            "the shared data key is unwrapped on the signed-in computer");
        using var specialist = Connect(Guid.NewGuid(), specialistInvite);
        await specialist.RefreshAsync();
        Require(specialist.Role == ShareRole.Specialist, "Cloudflare authenticates the member as a specialist");
        await ExpectSharingFailure(() => specialist.ListMembersAsync(), SharedAccess.Denied);
        await ExpectSharingFailure(() => specialist.PromoteMemberAsync(member.Id), SharedAccess.Denied);
        await ExpectSharingFailure(() => Task.Run(() => specialist.DeleteSubmissions([submission])), SharedAccess.Denied);
        await ExpectSharingFailure(() => Task.Run(() => specialist.SavePetition(caseFile, caseFile)), SharedAccess.Denied);
        var prior = await deviceB.ExportBackupAsync();
        await ExpectSharingFailure(() => specialist.ExportBackupAsync(), SharedAccess.Denied);
        await ExpectSharingFailure(() => specialist.RestoreBackupAsync(prior, prior.Revision), SharedAccess.Denied);
        var original = specialist.Load().Single(item => item.Id == task.Id);
        await ExpectSharingFailure(() => Task.Run(() => specialist.Save(original with { Owners = "Đổi người phụ trách" }, original)), SharedAccess.Denied);
        using (var wholeDatabaseWrite = new HttpRequestMessage(HttpMethod.Put, endpoint) { Content = new StringContent("fixture") })
        {
            wholeDatabaseWrite.Headers.Authorization = new AuthenticationHeaderValue("Bearer", specialistInvite.Key);
            wholeDatabaseWrite.Headers.Add("X-DangUy-Roles", "1");
            using var denied = await http.SendAsync(wholeDatabaseWrite);
            Require(denied.StatusCode == HttpStatusCode.Forbidden, "the Worker rejects a specialist replacing the encrypted database");
        }

        var progress = original with { Completed = WorkItem.Today, DueNote = "Ghi chú hạn", Result = "Có kết quả", Description = "Nội dung ghi chú" };
        specialist.Save(progress, original);
        await deviceB.RefreshAsync();
        Require(deviceB.Load().Single(item => item.Id == task.Id) == progress && deviceB.History(task.Id).Count == 3,
            "the existing Cloudflare replica receives all four fields and history while retaining other values");
        using (var fresh = Connect(Guid.NewGuid()))
        {
            await fresh.RefreshAsync();
            Require(fresh.Load().Single(item => item.Id == task.Id) == progress, "new clients replay pending specialist updates");
        }
        await ExpectSharingFailure(() => Task.Run(() => specialist.Save(original with { Result = "Bản cũ" }, original)), "đã được thay đổi");
        var adminEdited = progress with { Title = "Admin đã sửa tên" };
        deviceB.Save(adminEdited, progress);
        await specialist.RefreshAsync();
        Require(specialist.Load().Single(item => item.Id == task.Id) == adminEdited && specialist.History(task.Id).Count == 4,
            "an admin snapshot includes specialist progress and its history after compaction");

        await ExpectSharingFailure(() => deviceB.RestoreBackupAsync(prior, prior.Revision), "đã thay đổi");
        await deviceB.RestoreBackupAsync(prior, (await deviceB.ExportBackupAsync()).Revision);
        await specialist.RefreshAsync();
        Require(specialist.Load().Single(row => row.Id == task.Id) == original && specialist.LoadSubmissions().Single() == submission,
            "cloud restore publishes the entire database without affecting accounts");
        deviceB.Save(adminEdited, original);
        await deviceB.PromoteMemberAsync(member.Id);
        await specialist.RefreshAsync();
        Require(specialist.Role == ShareRole.Admin && (await specialist.ListMembersAsync()).Single(entry => entry.Id == member.Id).Role == ShareRole.Admin,
            "a promoted Cloudflare member receives admin permissions on an unchanged database version with the same account");
        specialist.Save(adminEdited with { Owners = "Admin mới" }, adminEdited);
    }
}
