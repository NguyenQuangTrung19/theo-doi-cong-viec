using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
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
    private static ReadOnlySpan<byte> EnvelopePurpose => "DangUy cloud database v1"u8;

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
    private volatile string? connectionError;
    private bool disposed;

    public ShareSnapshot Snapshot => snapshot;
    public bool HasSnapshot => version is not null;
    public string? ConnectionError => connectionError;
    internal bool CanSeed => version == EmptyVersion;

    internal CloudWorkStore(ShareInvite invite, Guid device, HttpClient? testClient = null)
    {
        this.device = device;
        dataKey = Convert.FromHexString(invite.DataKey!);
        client = testClient ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { BaseAddress = invite.Url, Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxEncodedBytes };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", invite.Key);
        folder = Directory.CreateTempSubdirectory("danguy-cloud-").FullName;
        replicaFile = Path.Combine(folder, "current.db");
        candidateFile = Path.Combine(folder, "candidate.db");
        receivedFile = Path.Combine(folder, "transfer.db");
        replica = new WorkStore(replicaFile).ForDevice(device);
    }

    public IReadOnlyList<WorkItem> Load() => snapshot.Work;
    public IReadOnlyList<Petition> LoadPetitions() => snapshot.Petitions;
    public bool HasDeletedWork() => snapshot.UndoWork;
    public bool HasDeletedPetitions() => snapshot.UndoPetitions;
    public string? GetSetting(string key) => snapshot.Options.GetValueOrDefault(key);

    public IReadOnlyList<string> History(string itemId) => InSessionAsync(() =>
        Task.FromResult(HasSnapshot ? replica.History(itemId) : Array.Empty<string>())).GetAwaiter().GetResult();
    public int Import(IEnumerable<WorkItem> items) => Change(store => store.Import(items));
    public int ImportPetitions(IEnumerable<Petition> items) => Change(store => store.ImportPetitions(items));
    public void Save(WorkItem item, WorkItem? previous) => Change(store => store.Save(item, previous));
    public void SavePetition(Petition item, Petition? previous) => Change(store => store.SavePetition(item, previous));
    public int DeleteWork(IReadOnlyList<WorkItem> items) => Change(store => store.DeleteWork(items));
    public int DeletePetitions(IReadOnlyList<Petition> items) => Change(store => store.DeletePetitions(items));
    public int UndoWorkDeletion() => Change(store => store.UndoWorkDeletion());
    public int UndoPetitionDeletion() => Change(store => store.UndoPetitionDeletion());
    public void SetSetting(string key, string value) => Change(store => store.SetSetting(key, value));

    public Task RefreshAsync() => InSessionAsync(PullAsync);

    internal Task SeedAsync(WorkStore source) => InSessionAsync(async () =>
    {
        await PullAsync().ConfigureAwait(false);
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

    internal Task BackupAsync(string destination) => InSessionAsync(async () =>
    {
        await PullAsync().ConfigureAwait(false);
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

    private async Task<bool> PullAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "");
        if (version is { } known) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(known));
        using var response = await client.SendAsync(request).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            connectionError = null;
            return false;
        }

        CheckResponse(response);
        var next = GetVersion(response);
        try
        {
            if (response.StatusCode == HttpStatusCode.NoContent && next == EmptyVersion)
                new WorkStore(receivedFile).Initialize();
            else if (response.StatusCode == HttpStatusCode.OK && next != EmptyVersion)
            {
                var encoded = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (encoded.Length > MaxEncodedBytes) throw new InvalidDataException("Dữ liệu Cloudflare vượt dung lượng hỗ trợ.");
                File.WriteAllBytes(receivedFile, Decrypt(encoded));
                new WorkStore(receivedFile).ValidateBackup();
            }
            else throw new HttpRequestException("Invalid Cloudflare response.");
            InstallReplica(next);
            return true;
        }
        finally { DeleteDatabase(receivedFile); }
    }

    private async Task<bool> PublishAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "")
        {
            Content = new StringContent(Encrypt(receivedFile), Encoding.ASCII, "text/plain")
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue(version!));
        using var response = await client.SendAsync(request).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed) return false;
        CheckResponse(response);
        if (response.StatusCode != HttpStatusCode.NoContent) throw new HttpRequestException("Invalid Cloudflare response.");
        InstallReplica(GetVersion(response));
        return true;
    }

    private void InstallReplica(string next)
    {
        var current = new WorkStore(receivedFile).ForDevice(device).ReadSharedSnapshot();
        File.Move(receivedFile, replicaFile, overwrite: true);
        snapshot = current;
        version = next;
        connectionError = null;
    }

    private void CheckResponse(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        connectionError = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Mã kết nối Cloudflare không còn hợp lệ.",
            HttpStatusCode.TooManyRequests => "Cloudflare đã giới hạn truy cập. Hãy kiểm tra hạn mức gói Free.",
            _ => $"Dịch vụ Cloudflare chưa xử lý được yêu cầu (HTTP {(int)response.StatusCode})."
        };
        throw new InvalidOperationException(connectionError);
    }

    private static string GetVersion(HttpResponseMessage response) =>
        response.Headers.ETag is { IsWeak: false } tag ? tag.Tag : throw new HttpRequestException("Missing Cloudflare version.");

    private string Encrypt(string database)
    {
        var size = new FileInfo(database).Length;
        if (size > MaxPayloadBytes - EnvelopeSize)
            throw new InvalidOperationException("Bộ dữ liệu vượt giới hạn 24 MB của chế độ Cloudflare.");
        var plaintext = File.ReadAllBytes(database);
        var encrypted = new byte[EnvelopeSize + plaintext.Length];
        RandomNumberGenerator.Fill(encrypted.AsSpan(0, NonceSize));
        using var cipher = new AesGcm(dataKey, TagSize);
        cipher.Encrypt(encrypted.AsSpan(0, NonceSize), plaintext, encrypted.AsSpan(EnvelopeSize),
            encrypted.AsSpan(NonceSize, TagSize), EnvelopePurpose);
        return Convert.ToBase64String(encrypted);
    }

    private byte[] Decrypt(string encoded)
    {
        var encrypted = Convert.FromBase64String(encoded);
        if (encrypted.Length <= EnvelopeSize) throw new InvalidDataException("Bộ dữ liệu Cloudflare không hợp lệ.");
        var plaintext = new byte[encrypted.Length - EnvelopeSize];
        using var cipher = new AesGcm(dataKey, TagSize);
        cipher.Decrypt(encrypted.AsSpan(0, NonceSize), encrypted.AsSpan(EnvelopeSize),
            encrypted.AsSpan(NonceSize, TagSize), plaintext, EnvelopePurpose);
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
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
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
