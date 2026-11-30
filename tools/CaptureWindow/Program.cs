using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Runs one DraftCapture server per (client, profile) pair, one after the other, on fixed ports and one fixed
// certificate, and exposes a small control API on the LAN address so a client on another machine can learn what to
// connect to and say when it is done. It binds only the capture ports and the control port, on one address.
//
//   GET  /window            window description: certificate hash, ports, every run and its state
//   GET  /current           the run that is ready now (state "ready"), or {"state":"waiting"}
//   GET  /cert.pem          the PUBLIC certificate (the private key never leaves this host)
//   POST /done/{label}      the client has finished connecting for that run
//   GET  /captures          names of the capture files written so far
//   GET  /captures/{name}   one capture file (JSON only)
//
// The window ends when every run is finished or the overall time limit passes; every child process is stopped.
var options = WindowOptions.Parse(args);
Directory.CreateDirectory(options.OutDirectory);
var certificatePem = await File.ReadAllTextAsync(options.CertificatePath).ConfigureAwait(false);
var certificateHash = DraftCaptureRun.HashOf(certificatePem);

var runs = new List<RunState>();
foreach (var client in options.Clients)
{
    foreach (var profile in options.Profiles)
    {
        runs.Add(new RunState($"{options.LabelPrefix}-{client}-{profile.Name}", client, profile));
    }
}

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(kestrel =>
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
                    X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null)
                );
            }
        }
    )
);
var app = builder.Build();
var gate = new Lock();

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
                    quicUdpPort = options.QuicPort,
                    pageTcpPort = options.PagePort,
                    certSha256Hex = certificateHash.Hex,
                    certSha256Base64 = certificateHash.Base64,
                    runs = runs.Select(r => new
                    {
                        r.Label,
                        r.Client,
                        profile = r.Profile.Name,
                        state = r.State.ToString().ToUpperInvariant(),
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
            return current is null
                ? Results.Json(new { state = "waiting" })
                : Results.Json(
                    new
                    {
                        state = "ready",
                        label = current.Label,
                        client = current.Client,
                        profile = current.Profile.Name,
                        address = options.Address.ToString(),
                        quicUdpPort = options.QuicPort,
                        pageTcpPort = options.PagePort,
                        certSha256Hex = certificateHash.Hex,
                        certSha256Base64 = certificateHash.Base64,
                        url = $"https://{options.Address}:{options.QuicPort}/capture",
                    }
                );
        }
    }
);
app.MapGet("/safari", () => Results.Content(SafariPage.Html, "text/html"));
app.MapGet("/cert.pem", () => Results.Text(certificatePem, "application/x-pem-file"));
app.MapPost(
    "/done/{label}",
    async (string label, HttpRequest request) =>
    {
        using var reader = new StreamReader(request.Body);
        var text = await reader.ReadToEndAsync().ConfigureAwait(false);
        lock (gate)
        {
            var run = runs.FirstOrDefault(r => r.Label == label);
            if (run is null)
            {
                return Results.NotFound();
            }

            run.ClientResult = text.Length > 200 ? text[..200] : text;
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
        if (name != Path.GetFileName(name) || !name.EndsWith(".json", StringComparison.Ordinal))
        {
            return Results.NotFound();
        }

        var path = Path.Combine(options.OutDirectory, name);
        return File.Exists(path)
            ? Results.File(Path.GetFullPath(path), "application/json")
            : Results.NotFound();
    }
);

await app.StartAsync().ConfigureAwait(false);
Console.WriteLine(
    $"control http://{options.Address}:{options.ControlPort}/window ; {runs.Count} runs"
);

using var windowLimit = new CancellationTokenSource(options.WindowTimeout);
try
{
    foreach (var run in runs)
    {
        windowLimit.Token.ThrowIfCancellationRequested();
        await new DraftCaptureRun(options, run)
            .ExecuteAsync(gate, windowLimit.Token)
            .ConfigureAwait(false);
    }

    Console.WriteLine("all runs finished");
    // Keep the control API up a little longer so a page that is still polling can show its final result.
    await Task.Delay(TimeSpan.FromSeconds(60), windowLimit.Token).ConfigureAwait(false);
}
catch (OperationCanceledException)
{
    Console.WriteLine("window time limit reached");
}
finally
{
    await app.StopAsync().ConfigureAwait(false);
}

return 0;
