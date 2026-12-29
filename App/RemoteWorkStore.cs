using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DangUy;

internal sealed class RemoteWorkStore : ISharedWorkStore
{
    private readonly HttpClient client;
    private readonly Guid device;
    private readonly SemaphoreSlim requests = new(1);
    private volatile ShareSnapshot snapshot = new([], [], false, false, new());
    private string? snapshotJson;
    private volatile string? connectionError;
    private volatile int role = -1;
    private volatile bool supportsAccounts;
    public string? ConnectionError => connectionError;
    public ShareRole? Role => role is >= 0 and <= 1 ? (ShareRole)role : null;
    public bool SupportsAccounts => supportsAccounts;
    public bool HasSnapshot => Volatile.Read(ref snapshotJson) is not null;
    public ShareSnapshot Snapshot => snapshot;

    internal RemoteWorkStore(ShareInvite invite, Guid device)
    {
        this.device = device;
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                cert is not null && DateTime.UtcNow >= cert.NotBefore.ToUniversalTime() && DateTime.UtcNow <= cert.NotAfter.ToUniversalTime() &&
                string.Equals(cert.GetCertHashString(HashAlgorithmName.SHA256), invite.Fingerprint, StringComparison.OrdinalIgnoreCase)
        };
        client = new HttpClient(handler) { BaseAddress = invite.Url, Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", invite.Key);
    }

    public IReadOnlyList<WorkItem> Load() => snapshot.Work;
    public IReadOnlyList<Petition> LoadPetitions() => snapshot.Petitions;
    public IReadOnlyList<Submission> LoadSubmissions() => snapshot.Submissions;
    public bool HasDeletedWork() => snapshot.UndoWork;
    public bool HasDeletedPetitions() => snapshot.UndoPetitions;
    public bool HasDeletedSubmissions() => snapshot.UndoSubmissions;
    public string? GetSetting(string key) => snapshot.Options.GetValueOrDefault(key);
    public IReadOnlyList<string> History(string itemId) => Send(ShareOperation.History, itemId).History ?? [];
    public int Import(IEnumerable<WorkItem> items) => Send(ShareOperation.ImportWork, items).Count;
    public int ImportPetitions(IEnumerable<Petition> items) => Send(ShareOperation.ImportPetitions, items).Count;
    public int ImportSubmissions(IEnumerable<Submission> items) => Send(ShareOperation.ImportSubmissions, items).Count;
    public void Save(WorkItem item, WorkItem? previous) => Send(ShareOperation.SaveWork, new ShareEdit<WorkItem>(item, previous));
    public void SavePetition(Petition item, Petition? previous) => Send(ShareOperation.SavePetition, new ShareEdit<Petition>(item, previous));
    public void SaveSubmission(Submission item, Submission? previous) => Send(ShareOperation.SaveSubmission, new ShareEdit<Submission>(item, previous));
    public int DeleteWork(IReadOnlyList<WorkItem> items) => Send(ShareOperation.DeleteWork, items).Count;
    public int DeletePetitions(IReadOnlyList<Petition> items) => Send(ShareOperation.DeletePetitions, items).Count;
    public int DeleteSubmissions(IReadOnlyList<Submission> items) => Send(ShareOperation.DeleteSubmissions, items).Count;
    public int UndoWorkDeletion() => Send(ShareOperation.UndoWork).Count;
    public int UndoPetitionDeletion() => Send(ShareOperation.UndoPetitions).Count;
    public int UndoSubmissionDeletion() => Send(ShareOperation.UndoSubmissions).Count;
    public void SetSetting(string key, string value) => Send(ShareOperation.SetOption, new ShareOption(key, value));

    public async Task<BackupData> ExportBackupAsync() =>
        (await ExchangeAsync(ShareOperation.ExportBackup, null).ConfigureAwait(false)).Backup
        ?? throw new InvalidOperationException("Hãy cập nhật ứng dụng trên máy chủ để tải bản sao lưu.");

    public Task RestoreBackupAsync(BackupData backup, string expectedRevision) =>
        ExchangeAsync(ShareOperation.RestoreBackup, new RestoreRequest(backup, expectedRevision));

    public Task RefreshAsync() => ExchangeAsync(ShareOperation.Snapshot, null);
    public async Task<ShareMember[]> ListMembersAsync() => (await ExchangeAsync(ShareOperation.ListMembers, null).ConfigureAwait(false)).Members ?? [];
    public Task AddMemberAsync(NewShareMember member) => ExchangeAsync(ShareOperation.AddMember, member);
    public Task PromoteMemberAsync(Guid memberId) => ExchangeAsync(ShareOperation.PromoteMember, memberId);

    private ShareResponse Send(ShareOperation operation, object? value = null) =>
        ExchangeAsync(operation, value).GetAwaiter().GetResult();

    private async Task<ShareResponse> ExchangeAsync(ShareOperation operation, object? value)
    {
        await requests.WaitAsync().ConfigureAwait(false);
        try
        {
            var request = new ShareRequest(operation, device, JsonSerializer.SerializeToElement(value, SharedProtocol.Json));
            using var response = await client.PostAsJsonAsync("", request, SharedProtocol.Json).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                role = -1;
                connectionError = "Mã kết nối đã thay đổi. Hãy xin mã mới từ máy chủ.";
                throw new InvalidOperationException(ConnectionError);
            }
            if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.Conflict &&
                response.StatusCode != HttpStatusCode.ServiceUnavailable && response.StatusCode != HttpStatusCode.Forbidden)
                throw new HttpRequestException($"Unexpected status {(int)response.StatusCode}.");
            var result = await response.Content.ReadFromJsonAsync<ShareResponse>(SharedProtocol.Json).ConfigureAwait(false)
                ?? throw new JsonException();
            connectionError = null;
            if (result.Error is { } error) throw new InvalidOperationException(error);
            role = result.Role is { } currentRole ? (int)currentRole : -1;
            supportsAccounts = result.SupportsAccounts;
            if (result.Snapshot is { } data && data.GetRawText() is var raw && raw != snapshotJson)
            {
                snapshot = data.Deserialize<ShareSnapshot>(SharedProtocol.Json) ?? throw new JsonException();
                Volatile.Write(ref snapshotJson, raw);
            }
            return result;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            connectionError = "Không kết nối được máy chủ. Kiểm tra mạng riêng và ứng dụng đang mở trên máy chủ.";
            throw new InvalidOperationException(ConnectionError, error);
        }
        finally { requests.Release(); }
    }

    public void Dispose() => client.Dispose();
}
