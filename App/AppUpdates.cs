using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DangUy;

internal sealed record AppRelease(Version Version, long Size, string Sha256);

internal sealed class AppUpdates(HttpClient client)
{
    private const string Releases = "https://github.com/NguyenQuangTrung19/theo-doi-cong-viec/releases";
    private const string Asset = "TheoDoiCongViec.exe";
    private sealed record Manifest(string Version, long Size, string Sha256);

    internal static readonly Version Current = Version.Parse(typeof(App).Assembly.GetName().Version!.ToString(3));
    internal static readonly AppUpdates Default = new(new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = Timeout.InfiniteTimeSpan });

    internal async Task<AppRelease?> CheckAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        // The redirect identifies the stable release without using the public API quota.
        using var latest = await SendAsync(HttpMethod.Head, new Uri(Releases + "/latest"), token);
        var location = latest.Headers.Location;
        const string prefix = Releases + "/tag/v";
        if ((int)latest.StatusCode is < 300 or > 399 || location is null || !location.IsAbsoluteUri ||
            !location.AbsoluteUri.StartsWith(prefix, StringComparison.Ordinal) ||
            !Version.TryParse(location.AbsoluteUri[prefix.Length..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || location.AbsoluteUri != prefix + version)
            throw new InvalidDataException("Chưa xác định được phiên bản phát hành trên GitHub.");
        if (version <= Current) return null;

        using var response = await GetAssetAsync(version, "update.json", token);
        await response.Content.LoadIntoBufferAsync(64 * 1024, token);
        var info = JsonSerializer.Deserialize<Manifest>(await response.Content.ReadAsByteArrayAsync(token));
        if (info is null || info.Version != version.ToString() || info.Size is <= 0 or > 536870912 ||
            info.Sha256 is not { Length: 64 } || !info.Sha256.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Thông tin bản cập nhật không hợp lệ.");
        return new AppRelease(version, info.Size, info.Sha256);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.UserAgent.ParseAdd($"TheoDoiCongViec/{Current}");
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> GetAssetAsync(Version version, string file, CancellationToken token)
    {
        var url = new Uri($"{Releases}/download/v{version}/{file}");
        for (var redirects = 0; redirects <= 3; redirects++)
        {
            var response = await SendAsync(HttpMethod.Get, url, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if ((int)response.StatusCode is < 300 or > 399 || location is null || !location.IsAbsoluteUri ||
                location.Scheme != Uri.UriSchemeHttps || !location.IsDefaultPort || location.UserInfo.Length != 0 ||
                location.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com"))
                break;
            url = location;
        }
        throw new InvalidDataException("Chưa tải được tệp phát hành chính thức. Vui lòng thử lại sau.");
    }

    internal async Task<string> DownloadAsync(AppRelease release, string directory, IProgress<int> progress, CancellationToken token)
    {
        if (release.Version <= Current) throw new InvalidOperationException("Phiên bản hiện tại đã mới nhất.");
        using var response = await GetAssetAsync(release.Version, Asset, token).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength is { } length && length != release.Size)
            throw new InvalidDataException("Dung lượng bản cập nhật không khớp.");

        var path = Path.Combine(directory, $".TheoDoiCongViec-{Guid.NewGuid():N}.tmp");
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        try
        {
            await using (output)
            {
                await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                var buffer = new byte[81920];
                var previous = -1;
                int count;
                while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    if (output.Position + count > release.Size) throw new InvalidDataException("Tệp cập nhật quá lớn.");
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    int percent = (int)(100L * output.Position / release.Size);
                    if (percent != previous) progress.Report(previous = percent);
                }
            }
            await VerifyFileAsync(path, release, token).ConfigureAwait(false);
            return path;
        }
        catch { File.Delete(path); throw; }
    }

    internal static async Task VerifyFileAsync(string path, AppRelease release, CancellationToken token)
    {
        await using var file = File.OpenRead(path);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false));
        if (file.Length != release.Size || !digest.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Tệp tải về không khớp mã kiểm tra SHA-256. Đã hủy cập nhật.");
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName != "TheoDoiCongViec" || info.OriginalFilename != "TheoDoiCongViec.dll" ||
            new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != release.Version)
            throw new InvalidDataException("Tên hoặc phiên bản của tệp tải về không khớp với bản phát hành.");
    }

    internal static void ReplaceAndLaunch(string executable, string staged, Action<string> launch)
    {
        var previous = executable + ".previous";
        if (File.Exists(previous) && FileVersionInfo.GetVersionInfo(previous).ProductName != "TheoDoiCongViec")
            throw new IOException("Tên tệp dành cho bản dự phòng đã được sử dụng.");
        File.Move(executable, previous, overwrite: true);
        bool installed = false;
        try
        {
            File.Move(staged, executable);
            installed = true;
            launch(executable);
        }
        catch
        {
            if (installed) File.Move(executable, staged);
            File.Move(previous, executable);
            throw;
        }
    }

    internal static void Restart(string path)
    {
        var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! };
        start.ArgumentList.Add("--after-update");
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var process = Process.Start(start) ?? throw new IOException("Chưa khởi động được bản cập nhật.");
    }
}
