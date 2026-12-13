using System;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

namespace DraftCapture;

/// <summary>The web server of the capture page: the page itself, and the one report the page posts back.</summary>
internal static class PageHost
{
    /// <summary>The most bytes of any request body the page server reads: the page posts one report.</summary>
    internal const int MAX_REQUEST_BYTES = 1024 * 1024;

    /// <summary>Builds the server; with a certificate it speaks HTTPS, else HTTP. The caller starts it.</summary>
    public static WebApplication Build(
        IPAddress address,
        int port,
        X509Certificate2? certificate,
        Action<JsonElement> attachReport
    )
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Limits.MaxRequestBodySize = MAX_REQUEST_BYTES;
            kestrel.Listen(
                address,
                port,
                listen =>
                {
                    listen.Protocols = HttpProtocols.Http1;
                    if (certificate is not null)
                    {
                        listen.UseHttps(certificate);
                    }
                }
            );
        });
        var app = builder.Build();
        app.MapGet("/", () => Results.Content(CapturePage.HTML, "text/html"));
        app.MapPost(
            "/report",
            async (HttpRequest request) =>
            {
                using var document = await JsonDocument
                    .ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted)
                    .ConfigureAwait(false);
                attachReport(document.RootElement);
                return Results.NoContent();
            }
        );
        return app;
    }
}
