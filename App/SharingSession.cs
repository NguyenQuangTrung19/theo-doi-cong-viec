using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace DangUy;

internal sealed class SharingSession : IAsyncDisposable
{
    private sealed record Profile(Guid Device, ShareHostConfig? Host = null, ShareInvite? Client = null,
        ShareEndpoint? LastServer = null, string? Username = null);
    private readonly string profilePath;
    private Profile profile;
    private SharedDataServer? server;

    internal WorkStore Local { get; }
    internal ISharedWorkStore? Remote { get; private set; }
    internal IWorkStore Store => (IWorkStore?)Remote ?? Local;
    internal ShareHostConfig? Host => profile.Host;
    internal ShareInvite? Client => profile.Client;
    internal ShareEndpoint? LastServer => profile.LastServer ?? (Client is { } invite ? ShareEndpoint.From(invite) : null);
    internal string? Username => profile.Username;
    internal bool Hosting => server is not null;
    internal string? HostError { get; private set; }
    internal bool IsAdmin => Remote is null || Remote.Role == ShareRole.Admin;
    internal bool CanManageMembers => Hosting || Remote is { Role: ShareRole.Admin, SupportsAccounts: true };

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
        try
        {
            if (!host.RolesEnabled)
            {
                host = host with { Invite = host.Invite with { Key = SharedAccess.NewKey() }, RolesEnabled = true };
                SaveProfile(profile with { Host = host });
            }
            server = await SharedDataServer.StartAsync(Local, host, OpenMembers(host));
        }
        catch (Exception error) { HostError = $"Chưa mở được máy chủ tại {host.Invite.Address}:{host.Invite.Port}. {error.Message}"; }
    }

    internal async Task HostAsync(IPAddress address, int port)
    {
        var config = Host is { } saved && saved.Invite.Address == address.ToString() && saved.Invite.Port == port
            ? saved : ShareHostConfig.Create(address, port);
        if (server is not null && Host == config) return;
        var next = await SharedDataServer.StartAsync(Local, config, OpenMembers(config));
        try { SaveProfile(profile with { Host = config, Client = null, Username = null }); }
        catch { await next.DisposeAsync(); throw; }
        await ReplaceConnections(next, null);
        HostError = null;
    }

    internal async Task SignInAsync(ShareEndpoint endpoint, string username, string password)
    {
        if (Hosting && Host is { } host && ShareEndpoint.From(host.Invite) == endpoint)
            throw new InvalidOperationException("Máy này đang làm máy chủ và có quyền Admin. Hãy đăng nhập tài khoản trên máy kết nối.");
        var invite = await SharedAccounts.SignInAsync(endpoint, username, password);
        await JoinAsync(invite, SharedAccounts.NormalizeUsername(username));
    }

    internal async Task JoinAsync(ShareInvite invite, string? username = null)
    {
        var next = Connect(invite);
        try
        {
            await next.RefreshAsync();
            if (username is null && next.Role != ShareRole.Admin) throw new SharePermissionException();
            SaveProfile(profile with { Client = invite, Host = null, LastServer = ShareEndpoint.From(invite), Username = username });
        }
        catch { next.Dispose(); throw; }
        await ReplaceConnections(null, next);
        HostError = null;
    }

    internal async Task UseLocalAsync()
    {
        SaveProfile(profile with { Host = null, Client = null, LastServer = LastServer });
        await ReplaceConnections(null, null);
        HostError = null;
    }

    private ISharedWorkStore Connect(ShareInvite invite) => invite.IsCloud
        ? new CloudWorkStore(invite, profile.Device)
        : new RemoteWorkStore(invite, profile.Device);

    private SharedMembers OpenMembers(ShareHostConfig config) => new(Path.Combine(Path.GetDirectoryName(profilePath)!,
        $"thanh-vien-{config.Invite.Fingerprint}.db"));

    internal Task<ShareMember[]> ListMembersAsync() => Remote?.ListMembersAsync() ?? Task.Run(HostMembers().List);

    internal ShareEndpoint MemberEndpoint => ShareEndpoint.From(Client ?? Host?.Invite ?? throw new SharePermissionException());

    internal async Task AddUserAsync(string name, string username, string password)
    {
        if (!CanManageMembers) throw new SharePermissionException();
        var invite = Client ?? Host?.Invite ?? throw new SharePermissionException();
        var member = await SharedAccounts.CreateAsync(invite, name, username, password).ConfigureAwait(false);
        if (Remote is { } remote) await remote.AddMemberAsync(member).ConfigureAwait(false);
        else await Task.Run(() => HostMembers().Add(member)).ConfigureAwait(false);
    }

    internal Task PromoteMemberAsync(Guid memberId) => Remote?.PromoteMemberAsync(memberId) ?? Task.Run(() => HostMembers().Promote(memberId));

    private SharedMembers HostMembers() => server?.Members ?? throw new SharePermissionException();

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
