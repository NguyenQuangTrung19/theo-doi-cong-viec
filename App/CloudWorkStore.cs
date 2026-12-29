using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DangUy;

internal sealed class CloudWorkStore : ISharedWorkStore
{
    private const string EmptyVersion = "\"0\"";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int EnvelopeSize = NonceSize + TagSize;
    private const int MaxPayloadBytes = 24 * 1024 * 1024;
    private const int MaxEncodedBytes = MaxPayloadBytes * 4 / 3;
    private const int MaxUpdateChars = 256 * 1024;
    private const string BaseHeader = "X-DangUy-Base";
    private const string UpdatesHeader = "X-DangUy-Updates";
    private static ReadOnlySpan<byte> EnvelopePurpose => "DangUy cloud database v1"u8;
    private static ReadOnlySpan<byte> ProgressPurpose => "DangUy cloud work progress v1"u8;
    private sealed record CloudProgress(long Sequence, DateTimeOffset Moment, string Payload);

    private readonly SemaphoreSlim operations = new(1);
    private readonly HttpClient client;
    private readonly byte[] dataKey;
    private readonly Guid device;
    private readonly string folder;
    private readonly string replicaFile;
    private readonly string candidateFile;
    private readonly string receivedFile;
    private readonly WorkStore replica;
    private volatile ShareSnapshot snapshot = new([], [], false, false, new());
    private volatile string? version;
    private string? baseVersion;
    private long lastUpdate;
    private volatile int role = -1;
    private volatile bool supportsAccounts;
    private volatile string? connectionError;
    private bool disposed;

    public ShareSnapshot Snapshot => snapshot;
    public bool HasSnapshot => version is not null;
    public string? ConnectionError => connectionError;
    public ShareRole? Role => role is >= 0 and <= 1 ? (ShareRole)role : null;
    public bool SupportsAccounts => supportsAccounts;
    internal bool CanSeed => version == EmptyVersion;

    internal CloudWorkStore(ShareInvite invite, Guid device, HttpClient? testClient = null)
    {
        this.device = device;
        dataKey = Convert.FromHexString(invite.DataKey!);
        client = testClient ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { BaseAddress = invite.Url, Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxEncodedBytes };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", invite.Key);
        client.DefaultRequestHeaders.Add("X-DangUy-Roles", "1");
        folder = Directory.CreateTempSubdirectory("danguy-cloud-").FullName;
        replicaFile = Path.Combine(folder, "current.db");
        candidateFile = Path.Combine(folder, "candidate.db");
        receivedFile = Path.Combine(folder, "transfer.db");
        replica = new WorkStore(replicaFile).ForDevice(device);
    }

    public IReadOnlyList<WorkItem> Load() => snapshot.Work;
    public IReadOnlyList<Petition> LoadPetitions() => snapshot.Petitions;
    public IReadOnlyList<Submission> LoadSubmissions() => snapshot.Submissions;
    public bool HasDeletedWork() => snapshot.UndoWork;
    public bool HasDeletedPetitions() => snapshot.UndoPetitions;
    public bool HasDeletedSubmissions() => snapshot.UndoSubmissions;
    public string? GetSetting(string key) => snapshot.Options.GetValueOrDefault(key);

    public IReadOnlyList<string> History(string itemId) => InSessionAsync(() =>
        Task.FromResult(HasSnapshot ? replica.History(itemId) : Array.Empty<string>())).GetAwaiter().GetResult();
    public int Import(IEnumerable<WorkItem> items) => Change(store => store.Import(items));
    public int ImportPetitions(IEnumerable<Petition> items) => Change(store => store.ImportPetitions(items));
    public int ImportSubmissions(IEnumerable<Submission> items) => Change(store => store.ImportSubmissions(items));
    public void Save(WorkItem item, WorkItem? previous)
    {
        if (Role == ShareRole.Specialist) SaveProgress(WorkProgress.Restrict(item, previous), previous!).GetAwaiter().GetResult();
        else Change(store => store.Save(item, previous));
    }
    public void SavePetition(Petition item, Petition? previous) => Change(store => store.SavePetition(item, previous));
    public void SaveSubmission(Submission item, Submission? previous) => Change(store => store.SaveSubmission(item, previous));
    public int DeleteWork(IReadOnlyList<WorkItem> items) => Change(store => store.DeleteWork(items));
    public int DeletePetitions(IReadOnlyList<Petition> items) => Change(store => store.DeletePetitions(items));
    public int DeleteSubmissions(IReadOnlyList<Submission> items) => Change(store => store.DeleteSubmissions(items));
    public int UndoWorkDeletion() => Change(store => store.UndoWorkDeletion());
    public int UndoPetitionDeletion() => Change(store => store.UndoPetitionDeletion());
    public int UndoSubmissionDeletion() => Change(store => store.UndoSubmissionDeletion());
    public void SetSetting(string key, string value) => Change(store => store.SetSetting(key, value));

    public Task RefreshAsync() => InSessionAsync(PullAsync);

    public Task<ShareMember[]> ListMembersAsync() => InSessionAsync(async () =>
    {
        using var response = await client.GetAsync("/v1/members").ConfigureAwait(false);
        CheckResponse(response);
        return await response.Content.ReadFromJsonAsync<ShareMember[]>(SharedProtocol.Json).ConfigureAwait(false) ?? throw new JsonException();
    });

    public Task AddMemberAsync(NewShareMember member) => InSessionAsync(async () =>
    {
        using var body = new StringContent(JsonSerializer.Serialize(member, SharedProtocol.Json), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/v1/members", body).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Conflict) throw new InvalidOperationException(SharedAccounts.DuplicateUsername);
        CheckResponse(response);
        return true;
    });

    public Task PromoteMemberAsync(Guid memberId) => InSessionAsync(async () =>
    {
        using var response = await client.PutAsync($"/v1/members/{memberId:D}", null).ConfigureAwait(false);
        CheckResponse(response);
        return true;
    });

    internal Task SeedAsync(WorkStore source) => InSessionAsync(async () =>
    {
        await PullAsync().ConfigureAwait(false);
        RequireAdmin();
        if (!CanSeed) throw new InvalidOperationException("Cloudflare đã có dữ liệu. Hãy kiểm tra danh sách dùng chung trước khi nhập tiếp.");
        try
        {
            source.Backup(receivedFile);
            new WorkStore(receivedFile).ValidateBackup();
            if (!await PublishAsync().ConfigureAwait(false))
            {
                await PullAsync().ConfigureAwait(false);
                throw new InvalidOperationException("Máy khác vừa chuyển dữ liệu lên Cloudflare. Dữ liệu đã chuyển được giữ lại.");
            }
            return true;
        }
        finally { DeleteDatabase(receivedFile); }
    });

    public Task<BackupData> ExportBackupAsync() => InSessionAsync(async () =>
    {
        await PullAsync().ConfigureAwait(false);
        RequireAdmin();
        return replica.ReadBackup();
    });

    public Task RestoreBackupAsync(BackupData backup, string expectedRevision) => InSessionAsync(async () =>
    {
        await PullAsync().ConfigureAwait(false);
        RequireAdmin();
        if (replica.ReadBackup().Revision != expectedRevision) throw new InvalidOperationException(BackupData.Conflict);
        try
        {
            var candidate = new WorkStore(candidateFile).ForDevice(device);
            candidate.Initialize();
            candidate.ReplaceData(replica.WithDeviceSettings(backup), restore: true);
            candidate.Backup(receivedFile);
            if (!await PublishAsync().ConfigureAwait(false)) throw new InvalidOperationException(BackupData.Conflict);
            return true;
        }
        finally
        {
            DeleteDatabase(candidateFile);
            DeleteDatabase(receivedFile);
        }
    });

    internal Task BackupAsync(string destination) => InSessionAsync(async () =>
    {
        await PullAsync().ConfigureAwait(false);
        RequireAdmin();
        replica.Backup(destination);
        return true;
    });

    private void Change(Action<WorkStore> operation) => Change(store =>
    {
        operation(store);
        return true;
    });

    private T Change<T>(Func<WorkStore, T> operation) => InSessionAsync(async () =>
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await PullAsync().ConfigureAwait(false);
            RequireAdmin();
            try
            {
                replica.Backup(candidateFile);
                var candidate = new WorkStore(candidateFile).ForDevice(device);
                var result = operation(candidate);
                candidate.Backup(receivedFile);
                if (await PublishAsync().ConfigureAwait(false)) return result;
            }
            finally
            {
                DeleteDatabase(candidateFile);
                DeleteDatabase(receivedFile);
            }
        }
        throw new InvalidOperationException("Dữ liệu đang được cập nhật từ thiết bị khác. Hãy thử lưu lại.");
    }).GetAwaiter().GetResult();

    private void RequireAdmin()
    {
        if (Role is null) throw new InvalidOperationException(SharedAccess.UpdateRequired);
        if (Role != ShareRole.Admin) throw new SharePermissionException();
    }

    private Task SaveProgress(WorkProgress progress, WorkItem previous) => InSessionAsync(async () =>
    {
        var payload = Encrypt(JsonSerializer.SerializeToUtf8Bytes(progress, SharedProtocol.Json), ProgressPurpose);
        if (payload.Length > MaxUpdateChars) throw new InvalidOperationException("Nội dung cập nhật vượt dung lượng hỗ trợ.");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await PullAsync().ConfigureAwait(false);
            var current = snapshot.Work.FirstOrDefault(item => item.Id == progress.Id);
            if (current is not null && progress.Apply(previous) == current) return true;
            if (current != previous) throw new InvalidOperationException(SharedAccess.Conflict);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/work-updates")
            {
                Content = new StringContent(payload, Encoding.ASCII, "text/plain")
            };
            request.Headers.IfMatch.Add(new EntityTagHeaderValue(version!));
            using var response = await client.SendAsync(request).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.PreconditionFailed) continue;
            CheckResponse(response);
            await PullAsync().ConfigureAwait(false);
            return true;
        }
        throw new InvalidOperationException("Dữ liệu đang được cập nhật từ thiết bị khác. Hãy thử lưu lại.");
    });

    private async Task<bool> PullAsync()
    {
        for (var attempt = 0; attempt < 3; attempt++)
            if (await PullVersionAsync().ConfigureAwait(false) is { } changed) return changed;
        throw new InvalidOperationException("Dữ liệu đang được cập nhật từ thiết bị khác. Hãy tải lại dữ liệu.");
    }

    private async Task<bool?> PullVersionAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "");
        if (version is { } known) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(known));
        if (baseVersion is { } cached) request.Headers.Add(BaseHeader, cached);
        using var response = await client.SendAsync(request).ConfigureAwait(false);
        ReadRole(response);
        supportsAccounts = response.Headers.Contains("X-DangUy-Accounts");
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            connectionError = null;
            return false;
        }

        CheckResponse(response);
        var next = GetVersion(response);
        var nextBase = response.Headers.TryGetValues(BaseHeader, out var baseValues) ? baseValues.Single() : next;
        var through = response.Headers.TryGetValues(UpdatesHeader, out var updates) ? long.Parse(updates.Single(), CultureInfo.InvariantCulture) : 0;
        var after = 0L;
        try
        {
            if (response.StatusCode == HttpStatusCode.NoContent && next == EmptyVersion)
                new WorkStore(receivedFile).Initialize();
            else if (response.StatusCode == HttpStatusCode.NoContent && nextBase == baseVersion && HasSnapshot)
            {
                replica.Backup(receivedFile);
                after = lastUpdate;
            }
            else if (response.StatusCode == HttpStatusCode.OK && next != EmptyVersion)
            {
                var encoded = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (encoded.Length > MaxEncodedBytes) throw new InvalidDataException("Dữ liệu Cloudflare vượt dung lượng hỗ trợ.");
                File.WriteAllBytes(receivedFile, Decrypt(encoded, EnvelopePurpose));
                new WorkStore(receivedFile).ValidateBackup();
            }
            else throw new HttpRequestException("Invalid Cloudflare response.");
            if (!await PullProgressAsync(next, after, through).ConfigureAwait(false)) return null;
            InstallReplica(next, nextBase, through);
            return true;
        }
        finally { DeleteDatabase(receivedFile); }
    }

    private async Task<bool> PullProgressAsync(string next, long after, long through)
    {
        var candidate = new WorkStore(receivedFile);
        while (after < through)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/work-updates?after={after.ToString(CultureInfo.InvariantCulture)}");
            request.Headers.IfMatch.Add(new EntityTagHeaderValue(next));
            using var response = await client.SendAsync(request).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.PreconditionFailed) return false;
            CheckResponse(response);
            var page = await response.Content.ReadFromJsonAsync<CloudProgress[]>(SharedProtocol.Json).ConfigureAwait(false);
            if (page is not { Length: > 0 } || page[^1].Sequence <= after || page[^1].Sequence > through)
                throw new InvalidDataException("Không đọc được các cập nhật nhiệm vụ.");

            // The worker stores specialist updates as opaque ciphertext. Replay only the allowed fields.
            var replay = new List<(WorkProgress, DateTimeOffset)>();
            foreach (var entry in page)
            {
                try
                {
                    var progress = JsonSerializer.Deserialize<WorkProgress>(Decrypt(entry.Payload, ProgressPurpose), SharedProtocol.Json);
                    if (progress is not null && !string.IsNullOrWhiteSpace(progress.Id)) replay.Add((progress, entry.Moment));
                }
                catch (Exception error) when (error is JsonException or CryptographicException or FormatException or InvalidDataException) { }
            }
            if (replay.Count > 0) candidate.ReplayProgress(replay);
            after = page[^1].Sequence;
        }
        return true;
    }

    private async Task<bool> PublishAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "")
        {
            Content = new StringContent(EncryptDatabase(receivedFile), Encoding.ASCII, "text/plain")
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue(version!));
        using var response = await client.SendAsync(request).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed) return false;
        CheckResponse(response);
        if (response.StatusCode != HttpStatusCode.NoContent) throw new HttpRequestException("Invalid Cloudflare response.");
        var published = GetVersion(response);
        InstallReplica(published, published, 0);
        return true;
    }

    private void InstallReplica(string next, string nextBase, long through)
    {
        var received = new WorkStore(receivedFile).ForDevice(device);
        // Older shared databases predate the submissions register.
        received.Initialize();
        var current = received.ReadSharedSnapshot();
        File.Move(receivedFile, replicaFile, overwrite: true);
        snapshot = current;
        baseVersion = nextBase;
        lastUpdate = through;
        version = next;
        connectionError = null;
    }

    private void CheckResponse(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        if (response.StatusCode == HttpStatusCode.Forbidden) throw new SharePermissionException();
        if (response.StatusCode == HttpStatusCode.UpgradeRequired) throw new InvalidOperationException(SharedAccess.UpdateRequired);
        if (response.StatusCode == HttpStatusCode.RequestEntityTooLarge) throw new InvalidOperationException("Dữ liệu gửi đi vượt dung lượng hỗ trợ.");
        connectionError = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Mã kết nối Cloudflare không còn hợp lệ.",
            HttpStatusCode.TooManyRequests => "Cloudflare đã giới hạn truy cập. Hãy kiểm tra hạn mức gói Free.",
            _ => $"Dịch vụ Cloudflare chưa xử lý được yêu cầu (HTTP {(int)response.StatusCode})."
        };
        throw new InvalidOperationException(connectionError);
    }

    private void ReadRole(HttpResponseMessage response) => role = response.Headers.TryGetValues("X-DangUy-Role", out var values) ?
        values.Single() switch { "Admin" => (int)ShareRole.Admin, "Specialist" => (int)ShareRole.Specialist, _ => -1 } : -1;

    private static string GetVersion(HttpResponseMessage response) =>
        response.Headers.ETag is { IsWeak: false } tag ? tag.Tag : throw new HttpRequestException("Missing Cloudflare version.");

    private string EncryptDatabase(string database)
    {
        var size = new FileInfo(database).Length;
        if (size > MaxPayloadBytes - EnvelopeSize)
            throw new InvalidOperationException("Bộ dữ liệu vượt giới hạn 24 MB của chế độ Cloudflare.");
        return Encrypt(File.ReadAllBytes(database), EnvelopePurpose);
    }

    private string Encrypt(byte[] plaintext, ReadOnlySpan<byte> purpose)
    {
        var encrypted = new byte[EnvelopeSize + plaintext.Length];
        RandomNumberGenerator.Fill(encrypted.AsSpan(0, NonceSize));
        using var cipher = new AesGcm(dataKey, TagSize);
        cipher.Encrypt(encrypted.AsSpan(0, NonceSize), plaintext, encrypted.AsSpan(EnvelopeSize),
            encrypted.AsSpan(NonceSize, TagSize), purpose);
        return Convert.ToBase64String(encrypted);
    }

    private byte[] Decrypt(string encoded, ReadOnlySpan<byte> purpose)
    {
        var encrypted = Convert.FromBase64String(encoded);
        if (encrypted.Length <= EnvelopeSize) throw new InvalidDataException("Bộ dữ liệu Cloudflare không hợp lệ.");
        var plaintext = new byte[encrypted.Length - EnvelopeSize];
        using var cipher = new AesGcm(dataKey, TagSize);
        cipher.Decrypt(encrypted.AsSpan(0, NonceSize), encrypted.AsSpan(EnvelopeSize),
            encrypted.AsSpan(NonceSize, TagSize), plaintext, purpose);
        return plaintext;
    }

    private async Task<T> InSessionAsync<T>(Func<Task<T>> operation)
    {
        await operations.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return await operation().ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            connectionError = "Chưa kết nối được với Cloudflare. Hãy kiểm tra Internet rồi tải lại dữ liệu.";
            throw new InvalidOperationException(connectionError, error);
        }
        catch (Exception error) when (error is CryptographicException or FormatException or InvalidDataException)
        {
            connectionError = "Chưa đọc được dữ liệu trên Cloudflare. Hãy dùng đúng mã kết nối và kiểm tra bản sao lưu.";
            throw new InvalidOperationException(connectionError, error);
        }
        finally { operations.Release(); }
    }

    private static void DeleteDatabase(string file)
    {
        File.Delete(file);
        File.Delete(file + "-wal");
        File.Delete(file + "-shm");
        File.Delete(file + "-journal");
    }

    public void Dispose()
    {
        client.Dispose();
        operations.Wait();
        try
        {
            if (disposed) return;
            disposed = true;
            CryptographicOperations.ZeroMemory(dataKey);
            DeleteDatabase(replicaFile);
            DeleteDatabase(candidateFile);
            DeleteDatabase(receivedFile);
            Directory.Delete(folder);
        }
        finally { operations.Release(); }
    }
}
