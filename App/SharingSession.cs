using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace DangUy;

internal sealed class SharingSession : IAsyncDisposable
{
    private sealed record Profile(Guid Device, ShareHostConfig? Host = null, ShareInvite? Client = null);
    private readonly string profilePath;
    private Profile profile;
    private SharedDataServer? server;

    internal WorkStore Local { get; }
    internal ISharedWorkStore? Remote { get; private set; }
    internal IWorkStore Store => (IWorkStore?)Remote ?? Local;
    internal ShareHostConfig? Host => profile.Host;
    internal ShareInvite? Client => profile.Client;
    internal bool Hosting => server is not null;
    internal string? HostError { get; private set; }

    internal SharingSession(string folder)
    {
        Local = new WorkStore(Path.Combine(folder, "cong-viec.db"));
        Local.Initialize();
        profilePath = Path.Combine(folder, "dung-chung.dat");
        profile = File.Exists(profilePath)
            ? JsonSerializer.Deserialize<Profile>(ProtectedData.Unprotect(File.ReadAllBytes(profilePath), null, DataProtectionScope.CurrentUser))
                ?? throw new InvalidDataException("Không đọc được cấu hình dùng chung.")
            : new Profile(Guid.NewGuid());
    }

    internal async Task StartAsync()
    {
        if (Client is { } invite) Remote = Connect(invite);
        if (Host is not { } host) return;
        try { server = await SharedDataServer.StartAsync(Local, host); }
        catch (Exception error) { HostError = $"Chưa mở được máy chủ tại {host.Invite.Address}:{host.Invite.Port}. {error.Message}"; }
    }

    internal async Task HostAsync(IPAddress address, int port)
    {
        var config = Host is { } saved && saved.Invite.Address == address.ToString() && saved.Invite.Port == port
            ? saved : ShareHostConfig.Create(address, port);
        if (server is not null && Host == config) return;
        var next = await SharedDataServer.StartAsync(Local, config);
        try { SaveProfile(profile with { Host = config, Client = null }); }
        catch { await next.DisposeAsync(); throw; }
        await ReplaceConnections(next, null);
        HostError = null;
    }

    internal async Task JoinAsync(ShareInvite invite)
    {
        var next = Connect(invite);
        try
        {
            await next.RefreshAsync();
            SaveProfile(profile with { Client = invite, Host = null });
        }
        catch { next.Dispose(); throw; }
        await ReplaceConnections(null, next);
        HostError = null;
    }

    internal async Task UseLocalAsync()
    {
        SaveProfile(profile with { Host = null, Client = null });
        await ReplaceConnections(null, null);
        HostError = null;
    }

    private ISharedWorkStore Connect(ShareInvite invite) => invite.IsCloud
        ? new CloudWorkStore(invite, profile.Device)
        : new RemoteWorkStore(invite, profile.Device);

    private async Task ReplaceConnections(SharedDataServer? nextServer, ISharedWorkStore? nextRemote)
    {
        var previous = server;
        server = nextServer;
        Remote?.Dispose();
        Remote = nextRemote;
        if (previous is not null) await previous.DisposeAsync().ConfigureAwait(false);
    }

    private void SaveProfile(Profile next)
    {
        var temporary = profilePath + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(next), null, DataProtectionScope.CurrentUser));
            File.Move(temporary, profilePath, overwrite: true);
            profile = next;
        }
        finally { File.Delete(temporary); }
    }

    public async ValueTask DisposeAsync() => await ReplaceConnections(null, null).ConfigureAwait(false);
}
