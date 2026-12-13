using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class PageHostTests
{
    private static async Task<(
        WebApplication App,
        Uri Address,
        List<JsonElement> Reports
    )> StartAsync()
    {
        var reports = new List<JsonElement>();
        var app = PageHost.Build(
            IPAddress.Loopback,
            0,
            null,
            report => reports.Add(report.Clone())
        );
        await app.StartAsync().ConfigureAwait(false);
        var address = new Uri(
            app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.Single()
        );
        return (app, address, reports);
    }

    private static async Task<HttpStatusCode> PostReportAsync(Uri address, string json)
    {
        using var client = new HttpClient();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client
            .PostAsync(new Uri(address, "/report"), content, CancellationToken.None)
            .ConfigureAwait(false);
        return response.StatusCode;
    }

    [Test]
    public async Task AReportOfTheCapturePageIsAttached()
    {
        var (app, address, reports) = await StartAsync().ConfigureAwait(false);
        try
        {
            var status = await PostReportAsync(address, """{"ready":true}""").ConfigureAwait(false);

            await Assert.That(status).IsEqualTo(HttpStatusCode.NoContent);
            await Assert.That(reports.Count).IsEqualTo(1);
            await Assert.That(reports[0].GetProperty("ready").GetBoolean()).IsTrue();
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task AReportOverTheLimitIsRefusedAndNeverAttached()
    {
        var (app, address, reports) = await StartAsync().ConfigureAwait(false);
        try
        {
            var json = "{\"x\":\"" + new string('a', PageHost.MAX_REQUEST_BYTES) + "\"}";

            var status = await PostReportAsync(address, json).ConfigureAwait(false);

            await Assert.That(status).IsEqualTo(HttpStatusCode.RequestEntityTooLarge);
            await Assert.That(reports.Count).IsEqualTo(0);
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }
}
