// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DraftCapture;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

[assembly: SupportedOSPlatform("linux")]
[assembly: SupportedOSPlatform("macos")]
[assembly: SupportedOSPlatform("windows")]

var options = CaptureOptions.Parse(args);
var profiles = DraftProfiles.Build(
    options.MaxSessions,
    options.InitialMaxStreams,
    options.InitialMaxData
);
if (options.PrintProfiles)
{
    foreach (var profile in profiles)
    {
        Console.WriteLine($"{profile.Name}: {profile.Description}");
        foreach (var setting in profile.Settings)
        {
            Console.WriteLine(
                $"    0x{setting.Id:x} = {setting.Value}  {Http3.GetSettingName(setting.Id)}"
            );
        }
    }

    return 0;
}

var selected = options.CustomSettings is not null
    ? new DraftProfile("custom", "settings given on the command line", options.CustomSettings)
    : profiles.FirstOrDefault(p => p.Name == options.Profile)
        ?? throw new ArgumentException(
            $"Unknown profile '{options.Profile}'. Use --list-profiles."
        );
IReadOnlyList<Setting> serverSettings =
[
    .. options.NoBase ? [] : DraftProfiles.Base,
    .. selected.Settings,
];

if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()))
{
    throw new PlatformNotSupportedException(
        "System.Net.Quic runs on Linux, macOS and Windows only."
    );
}

if (options.QuicDatagrams)
{
    if (!OperatingSystem.IsLinux())
    {
        throw new PlatformNotSupportedException(
            "Advertising QUIC datagrams goes through libmsquic.so.2 and is implemented for Linux only; pass --no-quic-datagrams."
        );
    }

    MsQuicDatagrams.EnableReceiveByDefault();
}

if (options.WriteCertDirectory is not null)
{
    using var created = TestCertificate.Create(
        TimeProvider.System,
        options.SubjectAlternativeNames
    );
    var (certificatePath, keyPath) = created.WritePemFiles(options.WriteCertDirectory);
    Console.WriteLine($"certificate={certificatePath}");
    Console.WriteLine($"key={keyPath}");
    Console.WriteLine(
        $"subject={created.Certificate.Subject} names={string.Join(',', created.Names)}"
    );
    Console.WriteLine(
        $"sha256={Convert.ToHexString(created.GetSha256()).ToLowerInvariant()} (copy only the certificate, never the key)"
    );
    return 0;
}

if ((options.CertificatePath is null) != (options.KeyPath is null))
{
    throw new ArgumentException("--cert and --key must be given together.");
}

using var certificate = options.CertificatePath is not null
    ? TestCertificate.Load(options.CertificatePath, options.KeyPath!)
    : TestCertificate.Create(TimeProvider.System, options.SubjectAlternativeNames);
Directory.CreateDirectory(options.OutDirectory);

// a reader that looks for the ready file before this run wrote it must not find an earlier run's ports
File.Delete(options.ReadyFile);

var captureServer = new CaptureServer(
    options,
    certificate,
    serverSettings,
    selected.Name,
    TimeProvider.System
);
await using var captureServerScope = captureServer.ConfigureAwait(false);
await captureServer.StartAsync().ConfigureAwait(false);

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(kestrel =>
    kestrel.Listen(
        IPAddress.Parse(options.PageAddress),
        options.HttpPort,
        listen =>
        {
            listen.Protocols = HttpProtocols.Http1;
            if (options.PageHttps)
            {
                listen.UseHttps(certificate.Certificate);
            }
        }
    )
);
var app = builder.Build();
app.MapGet("/", () => Results.Content(CapturePage.HTML, "text/html"));
app.MapPost(
    "/report",
    async (HttpRequest request) =>
    {
        using var document = await JsonDocument
            .ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted)
            .ConfigureAwait(false);
        captureServer.AttachReport(document.RootElement);
        return Results.NoContent();
    }
);
await app.StartAsync().ConfigureAwait(false);
var httpPort = new Uri(
    app.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!
        .Addresses.Single()
).Port;

var certPemPath = Path.Combine(options.OutDirectory, $"{options.Label}-server-cert.pem");
await File.WriteAllTextAsync(certPemPath, certificate.ExportPem()).ConfigureAwait(false);
var ready = new ReadyInfo
{
    QuicPort = captureServer.Port,
    HttpPort = httpPort,
    PageScheme = options.PageHttps ? "https" : "http",
    CertSha256Hex = Convert.ToHexString(certificate.GetSha256()).ToLowerInvariant(),
    CertSha256Base64 = Convert.ToBase64String(certificate.GetSha256()),
    SpkiSha256Base64 = Convert.ToBase64String(certificate.GetSpkiSha256()),
    CertPemPath = certPemPath,
};
await ready.WriteAsync(options.ReadyFile).ConfigureAwait(false);
Console.WriteLine(
    string.Create(
        CultureInfo.InvariantCulture,
        $"profile={selected.Name} quic-udp={ready.QuicPort} page-tcp={ready.HttpPort} label={options.Label}"
    )
);
Console.WriteLine(
    $"certificate subject={certificate.Certificate.Subject} names={string.Join(',', certificate.Names)} sha256={ready.CertSha256Hex}"
);

using var shutdown = new CancellationTokenSource();
using var runtimeLimit = new CancellationTokenSource(options.MaxRuntime);
using var limitRegistration = runtimeLimit.Token.Register(() =>
{
    Console.WriteLine("max runtime reached");
    captureServer.RequestExit();
});
var acceptLoop = captureServer.AcceptLoopAsync(shutdown.Token);
await captureServer.ExitRequested.ConfigureAwait(false);
await Task.Delay(options.Linger).ConfigureAwait(false);
await shutdown.CancelAsync().ConfigureAwait(false);
await acceptLoop.ConfigureAwait(false);
captureServer.Flush();
await app.StopAsync().ConfigureAwait(false);
Console.WriteLine("done");
return 0;
