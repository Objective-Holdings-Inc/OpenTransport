using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// The window's control API (see the endpoint list in <c>Program.cs</c>). It listens on the options' address and
/// control port; with port 0 the operating system picks the port, and <see cref="BoundAddress"/> says which.
/// </summary>
internal static class ControlApi
{
    /// <summary>The most characters of the body of <c>POST /done/{label}</c> that are kept and read.</summary>
    private const int MAX_RESULT_CHARACTERS = 200;

    /// <summary>The most bytes of any request body the control API reads.</summary>
    private const int MAX_REQUEST_BYTES = 64 * 1024;

    public static WebApplication Build(
        WindowOptions options,
        IReadOnlyList<RunState> runs,
        string certificatePem,
        CertificateHash certificateHash,
        Lock gate
    )
    {
        // the file may also hold the private key: what the window serves is the certificate alone
        var publicPem = DraftCaptureRun.PublicPemOf(certificatePem);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            // the control API takes a label and at most a short result: no request body of a peer is read past 64 KiB
            kestrel.Limits.MaxRequestBodySize = MAX_REQUEST_BYTES;
            kestrel.Listen(
                options.Address,
                options.ControlPort,
                listen =>
                {
                    if (options.ControlHttps)
                    {
                        // A browser page needs a secure context to use WebTransport, so the control API and the page
                        // are served over HTTPS with the same fixed certificate the capture server uses.
                        using var pem = X509Certificate2.CreateFromPemFile(
                            options.CertificatePath,
                            options.KeyPath
                        );
                        listen.UseHttps(
                            X509CertificateLoader.LoadPkcs12(
                                pem.Export(X509ContentType.Pkcs12),
                                null
                            )
                        );
                    }
                }
            );
        });
        var app = builder.Build();

        app.MapGet(
            "/window",
            () =>
            {
                lock (gate)
                {
                    return Results.Json(
                        new
                        {
                            address = options.Address.ToString(),
                            controlUrl = BoundAddress(app).ToString(),
                            certSha256Hex = certificateHash.Hex,
                            certSha256Base64 = certificateHash.Base64,
                            runs = runs.Select(r => new
                            {
                                r.Label,
                                r.Client,
                                profile = r.Profile.Name,
                                state = r.State.ToString().ToUpperInvariant(),
                                quicUdpPort = r.Ports?.Quic,
                                pageTcpPort = r.Ports?.Page,
                                result = r.ClientResult,
                            }),
                        }
                    );
                }
            }
        );
        app.MapGet(
            "/current",
            () =>
            {
                lock (gate)
                {
                    var current = runs.FirstOrDefault(r => r.State == RunStateKind.Ready);
                    if (current is null)
                    {
                        return Results.Json(new { state = "waiting" });
                    }

                    var ports =
                        current.Ports
                        ?? throw new InvalidOperationException(
                            $"Run {current.Label} is ready but has no bound ports."
                        );
                    return Results.Json(
                        new
                        {
                            state = "ready",
                            label = current.Label,
                            client = current.Client,
                            profile = current.Profile.Name,
                            address = options.Address.ToString(),
                            quicUdpPort = ports.Quic,
                            pageTcpPort = ports.Page,
                            certSha256Hex = certificateHash.Hex,
                            certSha256Base64 = certificateHash.Base64,
                            url = $"https://{options.Address}:{ports.Quic}/capture",
                        }
                    );
                }
            }
        );
        app.MapGet("/safari", () => Results.Content(SafariPage.HTML, "text/html"));
        app.MapGet("/cert.pem", () => Results.Text(publicPem, "application/x-pem-file"));
        app.MapPost(
            "/done/{label}",
            async (string label, HttpRequest request) =>
            {
                // the result is its first 200 characters: no more of the body is read
                using var reader = new StreamReader(request.Body);
                var buffer = new char[MAX_RESULT_CHARACTERS];
                var read = await reader
                    .ReadBlockAsync(buffer, 0, buffer.Length)
                    .ConfigureAwait(false);
                var text = new string(buffer, 0, read);
                lock (gate)
                {
                    var run = runs.FirstOrDefault(r => r.Label == label);
                    if (run is null)
                    {
                        return Results.NotFound();
                    }

                    // a run that is not running says nothing yet, and one that is over (or has been told it is) keeps its result
                    if (run.State != RunStateKind.Ready || run.Done.Task.IsCompleted)
                    {
                        return Results.Conflict();
                    }

                    run.ClientResult = text;
                    run.Done.TrySetResult();
                    return Results.NoContent();
                }
            }
        );
        app.MapGet(
            "/captures",
            () =>
                Results.Json(
                    Directory
                        .EnumerateFiles(options.OutDirectory, "*.json")
                        .Select(Path.GetFileName)
                        .Order(StringComparer.Ordinal)
                )
        );
        app.MapGet(
            "/captures/{name}",
            (string name) =>
            {
                // Only a plain file name of a JSON file in the output directory is served.
                if (
                    name != Path.GetFileName(name)
                    || !name.EndsWith(".json", StringComparison.Ordinal)
                )
                {
                    return Results.NotFound();
                }

                var path = Path.Combine(options.OutDirectory, name);
                return File.Exists(path)
                    ? Results.File(Path.GetFullPath(path), "application/json")
                    : Results.NotFound();
            }
        );
        return app;
    }

    /// <summary>The URI the started application is listening on, with the port the operating system chose.</summary>
    public static Uri BoundAddress(WebApplication app) =>
        new(
            app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.Single()
        );
}
