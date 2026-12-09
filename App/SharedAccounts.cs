using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace DangUy;

internal sealed record ShareEndpoint(string Address, int Port, string Fingerprint, bool IsCloud)
{
    private const string Prefix = "DANGUY-SERVER1-";

    internal static ShareEndpoint From(ShareInvite invite) => new(invite.Address, invite.Port, invite.Fingerprint, invite.IsCloud);

    internal string Encode() => IsCloud ? $"https://{Address}" : Prefix + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(this));

    internal static ShareEndpoint Parse(string code)
    {
        code = code.Trim();
        var webAddress = code.Contains("://", StringComparison.Ordinal) ? code : "https://" + code;
        if (Uri.TryCreate(webAddress, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort &&
            url.UserInfo.Length == 0 && url.PathAndQuery == "/" && url.Fragment.Length == 0 && ShareInvite.IsCloudHost(url.Host))
            return new(url.Host, 443, "", true);
        try
        {
            if (!code.StartsWith(Prefix, StringComparison.Ordinal) || code.Length > 1500) throw new FormatException();
            var endpoint = JsonSerializer.Deserialize<ShareEndpoint>(Convert.FromBase64String(code[Prefix.Length..]), SharedProtocol.Json);
            if (endpoint is null || !endpoint.IsValid()) throw new FormatException();
            return endpoint;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or JsonException)
        {
            throw new InvalidOperationException("Địa chỉ kết nối không hợp lệ. Hãy lấy địa chỉ trong mục Quản lý người dùng.");
        }
    }

    private bool IsValid() => IsCloud
        ? ShareInvite.IsCloudHost(Address) && Port == 443 && Fingerprint.Length == 0
        : IPAddress.TryParse(Address, out var address) && ShareInvite.IsPrivateAddress(address) && Port is >= 1024 and <= 65535 &&
            Fingerprint.Length == 64 && Array.TrueForAll(Fingerprint.ToCharArray(), char.IsAsciiHexDigit);

    internal HttpClient OpenClient()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        if (!IsCloud)
        {
            handler.UseProxy = false;
            handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null && DateTime.UtcNow >= certificate.NotBefore.ToUniversalTime() && DateTime.UtcNow <= certificate.NotAfter.ToUniversalTime() &&
                string.Equals(certificate.GetCertHashString(HashAlgorithmName.SHA256), Fingerprint, StringComparison.OrdinalIgnoreCase);
        }
        return new HttpClient(handler)
        {
            BaseAddress = new Uri(IsCloud ? $"https://{Address}/" : $"https://{Address}:{Port}/"),
            Timeout = TimeSpan.FromSeconds(IsCloud ? 20 : 8)
        };
    }
}

internal sealed record ShareAccountSession(string? EncryptedDataKey);

internal static class SharedAccounts
{
    internal const string InvalidLogin = "Tên đăng nhập hoặc mật khẩu không đúng.";
    internal const string DuplicateUsername = "Tên đăng nhập đã được sử dụng.";
    private const int Iterations = 600_000;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static ReadOnlySpan<byte> Purpose => "DangUy account data key v1"u8;

    internal static bool ValidUsername(string value) => value.Length is >= 3 and <= 48 &&
        Array.TrueForAll(value.ToCharArray(), ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_' or '-');

    internal static string NormalizeUsername(string value) => value.Trim().ToLowerInvariant();

    internal static Task<NewShareMember> CreateAsync(ShareInvite source, string name, string username, string password) => Task.Run(() =>
    {
        if (name.Trim().Length is < 1 or > 100) throw new InvalidOperationException("Nhập họ tên từ 1 đến 100 ký tự.");
        username = NormalizeUsername(username);
        if (!ValidUsername(username)) throw new InvalidOperationException("Tên đăng nhập cần 3–48 ký tự, dùng chữ không dấu, số, dấu chấm, gạch dưới hoặc gạch ngang.");
        if (password.Length is < 12 or > 128) throw new InvalidOperationException("Mật khẩu cần từ 12 đến 128 ký tự.");
        var secret = Derive(ShareEndpoint.From(source), username, password);
        try
        {
            var key = GetBearer(secret);
            var envelope = source.IsCloud ? ProtectDataKey(secret, source.DataKey!) : null;
            return new NewShareMember(Guid.NewGuid(), name.Trim(), SharedAccess.HashKey(key), username, envelope);
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    });

    internal static async Task<ShareInvite> SignInAsync(ShareEndpoint endpoint, string username, string password, HttpClient? testClient = null)
    {
        username = NormalizeUsername(username);
        if (!ValidUsername(username) || password.Length is < 12 or > 128) throw new InvalidOperationException(InvalidLogin);
        var secret = await Task.Run(() => Derive(endpoint, username, password)).ConfigureAwait(false);
        try
        {
            var key = GetBearer(secret);
            using var ownedClient = testClient is null ? endpoint.OpenClient() : null;
            var client = testClient ?? ownedClient!;
            using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/session");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await client.SendAsync(request).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException(InvalidLogin);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.UpgradeRequired)
                throw new InvalidOperationException("Hãy cập nhật máy chủ dùng chung để đăng nhập bằng tài khoản.");
            response.EnsureSuccessStatusCode();
            var session = await response.Content.ReadFromJsonAsync<ShareAccountSession>(SharedProtocol.Json).ConfigureAwait(false) ?? throw new JsonException();
            var dataKey = endpoint.IsCloud ? UnprotectDataKey(secret, session.EncryptedDataKey) : null;
            return new(endpoint.Address, endpoint.Port, endpoint.Fingerprint, key, dataKey);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            throw new InvalidOperationException("Chưa kết nối được máy chủ. Kiểm tra địa chỉ kết nối và mạng rồi thử lại.", error);
        }
        catch (Exception error) when (error is CryptographicException or FormatException or JsonException)
        {
            throw new InvalidOperationException("Không đọc được thông tin tài khoản. Hãy liên hệ Admin.", error);
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }

    internal static bool ValidEnvelope(string? envelope, bool cloud)
    {
        if (!cloud) return envelope is null;
        return envelope is { Length: 80 } && Convert.TryFromBase64String(envelope, stackalloc byte[NonceSize + TagSize + 32], out var length) &&
            length == NonceSize + TagSize + 32;
    }

    private static byte[] Derive(ShareEndpoint endpoint, string username, string password)
    {
        var salt = Encoding.UTF8.GetBytes(FormattableString.Invariant($"DangUy sign-in v1\n{endpoint.Address.ToLowerInvariant()}\n{endpoint.Port}\n{endpoint.Fingerprint.ToUpperInvariant()}\n{username}"));
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
    }

    private static string GetBearer(byte[] secret) => Convert.ToHexString(HMACSHA256.HashData(secret, "DangUy account bearer v1"u8));

    private static string ProtectDataKey(byte[] secret, string dataKey)
    {
        var envelope = new byte[NonceSize + TagSize + 32];
        var plaintext = Convert.FromHexString(dataKey);
        RandomNumberGenerator.Fill(envelope.AsSpan(0, NonceSize));
        try
        {
            using var cipher = new AesGcm(secret, TagSize);
            cipher.Encrypt(envelope.AsSpan(0, NonceSize), plaintext, envelope.AsSpan(NonceSize + TagSize), envelope.AsSpan(NonceSize, TagSize), Purpose);
            return Convert.ToBase64String(envelope);
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private static string UnprotectDataKey(byte[] secret, string? value)
    {
        if (!ValidEnvelope(value, cloud: true)) throw new FormatException();
        var envelope = Convert.FromBase64String(value!);
        Span<byte> plaintext = stackalloc byte[32];
        try
        {
            using var cipher = new AesGcm(secret, TagSize);
            cipher.Decrypt(envelope.AsSpan(0, NonceSize), envelope.AsSpan(NonceSize + TagSize), envelope.AsSpan(NonceSize, TagSize), plaintext, Purpose);
            return Convert.ToHexString(plaintext);
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }
}
