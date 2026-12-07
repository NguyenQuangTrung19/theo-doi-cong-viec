using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace DangUy;

internal sealed record SharedAddress(IPAddress Address, string Label);

internal sealed record ShareInvite(string Address, int Port, string Fingerprint, string Key)
{
    private const string Prefix = "DANGUY1-";
    internal const int DefaultPort = 46731;
    internal Uri Url => new($"https://{Address}:{Port}/v1/data");

    internal string Encode() => Prefix + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(this));

    internal static ShareInvite Parse(string code)
    {
        code = code.Trim();
        try
        {
            if (code.Length > 1500 || !code.StartsWith(Prefix, StringComparison.Ordinal)) throw new FormatException();
            var invite = JsonSerializer.Deserialize<ShareInvite>(Convert.FromBase64String(code[Prefix.Length..]));
            if (invite is null || !IPAddress.TryParse(invite.Address, out var address) || !IsPrivateAddress(address) ||
                invite.Port is < 1024 or > 65535 || Convert.FromHexString(invite.Fingerprint).Length != 32 ||
                Convert.FromHexString(invite.Key).Length != 32) throw new FormatException();
            return invite;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or JsonException)
        {
            throw new InvalidOperationException("Mã kết nối không hợp lệ. Hãy sao chép lại mã từ máy chủ.");
        }
    }

    internal static IReadOnlyList<SharedAddress> AvailableAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses
                .Where(item => IsPrivateAddress(item.Address) && !IPAddress.IsLoopback(item.Address))
                .Select(item => new SharedAddress(item.Address, $"{item.Address} ({adapter.Name})")))
            .OrderByDescending(item => item.Label.Contains("Tailscale", StringComparison.OrdinalIgnoreCase)).ToArray();

    private static bool IsPrivateAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var bytes = address.GetAddressBytes();
        return bytes[0] is 10 or 127 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
            bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 100 && bytes[1] is >= 64 and <= 127;
    }
}

internal sealed record ShareHostConfig(ShareInvite Invite, byte[] Certificate)
{
    internal static ShareHostConfig Create(IPAddress address, int port)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=DangUy", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var now = DateTimeOffset.UtcNow;
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(5));
        var fingerprint = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        return new(new(address.ToString(), port, fingerprint, Convert.ToHexString(RandomNumberGenerator.GetBytes(32))),
            certificate.Export(X509ContentType.Pfx));
    }
}

internal enum ShareOperation { Snapshot, History, SaveWork, SavePetition, ImportWork, ImportPetitions, DeleteWork, DeletePetitions, UndoWork, UndoPetitions, SetOption }
internal sealed record ShareRequest(ShareOperation Operation, Guid Device, JsonElement Data);
internal sealed record ShareEdit<T>(T Item, T? Previous) where T : class;
internal sealed record ShareOption(string Key, string Value);
internal sealed record ShareSnapshot(WorkItem[] Work, Petition[] Petitions, bool UndoWork, bool UndoPetitions, Dictionary<string, string> Options);
internal sealed record ShareResponse(JsonElement? Snapshot = null, string[]? History = null, int Count = 0, string? Error = null);

internal static class SharedProtocol
{
    internal static readonly JsonSerializerOptions Json = new(WorkStore.ModelJson)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };
}
