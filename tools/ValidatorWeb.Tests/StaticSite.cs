// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace ValidatorWeb.Tests;

/// <summary>
/// Serves a published Blazor WASM folder over HTTP on loopback. Kestrel binds port 0 and the site reports
/// the address it bound, so no port is chosen before the socket listens. Files under <c>/chunked/</c> are
/// sent without a Content-Length.
/// </summary>
internal sealed class StaticSite : IAsyncDisposable
{
    private const string CHUNKED_PREFIX = "chunked";

    private readonly WebApplication _app;

    private StaticSite(WebApplication app, string origin)
    {
        _app = app;
        Origin = origin;
    }

    /// <summary>The origin the server bound, for example <c>http://127.0.0.1:41233</c>, with no trailing slash.</summary>
    public string Origin { get; }

    public static async Task<StaticSite> StartAsync(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException("published site was not found at " + root);
        }

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        var files = new PhysicalFileProvider(Path.GetFullPath(root));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(
            new StaticFileOptions
            {
                FileProvider = files,
                ServeUnknownFileTypes = true,
                DefaultContentType = "application/octet-stream",
            }
        );
        app.MapGet(
            "/" + CHUNKED_PREFIX + "/{**path}",
            async (string path, HttpContext context) =>
            {
                var file = files.GetFileInfo(path);
                if (!file.Exists || file.IsDirectory)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                context.Response.ContentType = "application/json";
                var input = file.CreateReadStream();
                await using var inputScope = input.ConfigureAwait(false);
                await input
                    .CopyToAsync(context.Response.Body, context.RequestAborted)
                    .ConfigureAwait(false);
            }
        );
        await app.StartAsync().ConfigureAwait(false);
        var address = app
            .Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();
        return new StaticSite(app, address.TrimEnd('/'));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync().ConfigureAwait(false);
        await _app.DisposeAsync().ConfigureAwait(false);
    }
}
