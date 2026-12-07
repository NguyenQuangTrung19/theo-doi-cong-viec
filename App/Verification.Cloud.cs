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
        var task = new WorkItem { Title = "Nhiệm vụ Cloudflare đã mã hóa" };
        // Force the encrypted database across several D1 rows.
        var caseFile = new Petition { Content = "Hồ sơ thử", Steps = [new() { Note = new string('x', 1_100_000) }] };
        source.Save(task, null);
        source.SavePetition(caseFile);
        var deviceA = Guid.NewGuid();
        using (var invalid = Connect(Guid.NewGuid(), invite with { Key = new string('c', 64) }))
            await ExpectSharingFailure(invalid.RefreshAsync, "không còn hợp lệ");
        using var deviceB = Connect(Guid.NewGuid());

        using (var first = Connect(deviceA))
        {
            await first.RefreshAsync();
            Require(first.CanSeed, "an empty Cloudflare database can receive existing records");
            await first.SeedAsync(source);
            await deviceB.RefreshAsync();
            Require(deviceB.Load().Single() == task && deviceB.LoadPetitions().Single().Steps.Single().Note.Length == 1_100_000 &&
                deviceB.History(task.Id).Count == 1, "migration preserves tasks, long petition data, and history");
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
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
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
    }
}
