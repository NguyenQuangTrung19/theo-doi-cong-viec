using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

namespace DangUy;

internal sealed class SharedDataServer(WebApplication app, X509Certificate2 certificate) : IAsyncDisposable
{
    internal static async Task<SharedDataServer> StartAsync(WorkStore store, ShareHostConfig config)
    {
        var cert = X509CertificateLoader.LoadPkcs12(config.Certificate, null, X509KeyStorageFlags.UserKeySet);
        var invite = config.Invite;
        var expectedKey = Convert.FromHexString(invite.Key);
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 32 * 1024 * 1024;
            options.Listen(IPAddress.Parse(invite.Address), invite.Port, endpoint =>
            {
                endpoint.Protocols = HttpProtocols.Http1;
                endpoint.UseHttps(cert);
            });
        });
        var application = builder.Build();
        var server = new SharedDataServer(application, cert);
        application.MapPost("/v1/data", async (HttpContext context) =>
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            if (!HasAccess(authorization, expectedKey)) return Results.Unauthorized();
            try
            {
                var request = await context.Request.ReadFromJsonAsync<ShareRequest>(SharedProtocol.Json, context.RequestAborted);
                if (request is null || request.Device == Guid.Empty) return Results.BadRequest();
                return Results.Json(Execute(store.ForDevice(request.Device), request), SharedProtocol.Json);
            }
            catch (Exception error) when (error is JsonException or InvalidDataException)
            {
                return Results.BadRequest();
            }
            catch (InvalidOperationException error)
            {
                return Results.Json(new ShareResponse(Error: error.Message), SharedProtocol.Json, statusCode: 409);
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                return Results.Json(new ShareResponse(Error: "Máy chủ chưa xử lý được thay đổi. Hãy tải lại dữ liệu và thử lại."),
                    SharedProtocol.Json, statusCode: 503);
            }
        });
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await application.StartAsync(timeout.Token).ConfigureAwait(false);
            return server;
        }
        catch
        {
            await server.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static bool HasAccess(string header, byte[] expectedKey)
    {
        const string bearer = "Bearer ";
        if (header.Length != bearer.Length + 64 || !header.StartsWith(bearer, StringComparison.Ordinal)) return false;
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(header[bearer.Length..]), expectedKey); }
        catch (FormatException) { return false; }
    }

    private static ShareResponse Execute(WorkStore store, ShareRequest request)
    {
        var count = 0;
        switch (request.Operation)
        {
            case ShareOperation.Snapshot: break;
            case ShareOperation.History: return new(History: store.History(Read<string>(request)).ToArray());
            case ShareOperation.SaveWork:
                var work = Read<ShareEdit<WorkItem>>(request);
                store.Save(work.Item, work.Previous);
                break;
            case ShareOperation.SavePetition:
                var petition = Read<ShareEdit<Petition>>(request);
                store.SavePetition(petition.Item, petition.Previous);
                break;
            case ShareOperation.ImportWork: count = store.Import(Read<WorkItem[]>(request)); break;
            case ShareOperation.ImportPetitions: count = store.ImportPetitions(Read<Petition[]>(request)); break;
            case ShareOperation.DeleteWork: count = store.DeleteWork(Read<WorkItem[]>(request)); break;
            case ShareOperation.DeletePetitions: count = store.DeletePetitions(Read<Petition[]>(request)); break;
            case ShareOperation.UndoWork: count = store.UndoWorkDeletion(); break;
            case ShareOperation.UndoPetitions: count = store.UndoPetitionDeletion(); break;
            case ShareOperation.SetOption:
                var option = Read<ShareOption>(request);
                if (!SelectionCatalog.SharedKeys.Contains(option.Key, StringComparer.Ordinal)) throw new InvalidDataException();
                SelectionCatalog.Validate(option.Value);
                store.SetSetting(option.Key, option.Value);
                break;
            default: throw new InvalidDataException();
        }
        return new(Snapshot: JsonSerializer.SerializeToElement(store.ReadSharedSnapshot(), SharedProtocol.Json), Count: count);
    }

    private static T Read<T>(ShareRequest request) =>
        request.Data.Deserialize<T>(SharedProtocol.Json) ?? throw new InvalidDataException();

    public ValueTask DisposeAsync() => new(Task.Run(StopAsync));

    private async Task StopAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await app.StopAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        finally
        {
            try { await app.DisposeAsync().ConfigureAwait(false); }
            finally { certificate.Dispose(); }
        }
    }
}
