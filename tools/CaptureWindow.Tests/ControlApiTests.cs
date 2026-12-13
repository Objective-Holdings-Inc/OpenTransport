using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace CaptureWindow.Tests;

internal sealed class ControlApiTests
{
    private static readonly ProfileSpec _profile = new("all", "--profile", "all");

    // a certificate and its private key in one text, as a --cert file may hold them
    private static readonly string CombinedPem = MakeCombinedPem();

    private static string MakeCombinedPem()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=capture", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1)
        );
        return certificate.ExportCertificatePem() + "\n" + key.ExportPkcs8PrivateKeyPem();
    }

    private static WindowOptions LoopbackOptions() =>
        new()
        {
            Address = IPAddress.Loopback,
            CaptureDll = "unused.dll",
            CertificatePath = "unused.pem",
            KeyPath = "unused.key",
            OutDirectory = Environment.CurrentDirectory,
        };

    private static WebApplication Build(IReadOnlyList<RunState> runs, Lock? gate = null) =>
        ControlApi.Build(
            LoopbackOptions(),
            runs,
            CombinedPem,
            new CertificateHash("00", "AA=="),
            gate ?? new Lock()
        );

    private static async Task<JsonElement> GetAsync(HttpClient client, Uri address, string path)
    {
        var text = await client
            .GetStringAsync(new Uri(address, path), CancellationToken.None)
            .ConfigureAwait(false);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    [Test]
    public async Task TwoWindowsOnOneMachineBothStartAndListenOnDifferentControlPorts()
    {
        var first = Build([new RunState("a", "rust", _profile)]);
        var second = Build([new RunState("b", "rust", _profile)]);
        await first.StartAsync().ConfigureAwait(false);
        await second.StartAsync().ConfigureAwait(false);
        try
        {
            var firstAddress = ControlApi.BoundAddress(first);
            var secondAddress = ControlApi.BoundAddress(second);

            await Assert.That(firstAddress.Port).IsNotEqualTo(0);
            await Assert.That(secondAddress.Port).IsNotEqualTo(0);
            await Assert.That(firstAddress.Port).IsNotEqualTo(secondAddress.Port);
        }
        finally
        {
            await first.StopAsync().ConfigureAwait(false);
            await second.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task TheWindowReportsTheUriItIsListeningOn()
    {
        var app = Build([new RunState("a", "rust", _profile)]);
        await app.StartAsync().ConfigureAwait(false);
        try
        {
            var address = ControlApi.BoundAddress(app);
            using var client = new HttpClient();
            var window = await GetAsync(client, address, "/window").ConfigureAwait(false);

            await Assert
                .That(window.GetProperty("controlUrl").GetString())
                .IsEqualTo(address.ToString());
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task ARunReportsThePortsItsServerBoundOnceItIsReady()
    {
        var run = new RunState("a", "rust", _profile);
        var gate = new Lock();
        var app = Build([run], gate);
        await app.StartAsync().ConfigureAwait(false);
        try
        {
            var address = ControlApi.BoundAddress(app);
            using var client = new HttpClient();

            var before = await GetAsync(client, address, "/window").ConfigureAwait(false);
            var listed = before.GetProperty("runs")[0];
            await Assert
                .That(listed.GetProperty("quicUdpPort").ValueKind)
                .IsEqualTo(JsonValueKind.Null);
            await Assert
                .That(listed.GetProperty("pageTcpPort").ValueKind)
                .IsEqualTo(JsonValueKind.Null);
            var waiting = await GetAsync(client, address, "/current").ConfigureAwait(false);
            await Assert.That(waiting.GetProperty("state").GetString()).IsEqualTo("waiting");

            lock (gate)
            {
                run.Ports = new RunPorts(Quic: 50321, Page: 50322);
                run.State = RunStateKind.Ready;
            }

            var after = await GetAsync(client, address, "/window").ConfigureAwait(false);
            await Assert
                .That(after.GetProperty("runs")[0].GetProperty("quicUdpPort").GetInt32())
                .IsEqualTo(50321);
            var current = await GetAsync(client, address, "/current").ConfigureAwait(false);
            await Assert.That(current.GetProperty("quicUdpPort").GetInt32()).IsEqualTo(50321);
            await Assert.That(current.GetProperty("pageTcpPort").GetInt32()).IsEqualTo(50322);
            await Assert
                .That(current.GetProperty("url").GetString())
                .IsEqualTo("https://127.0.0.1:50321/capture");
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    private static async Task<(WebApplication App, Uri Address, RunState Run)> StartedRunAsync(
        RunStateKind state
    )
    {
        var run = new RunState("a", "rust", _profile) { State = state };
        var app = Build([run]);
        await app.StartAsync().ConfigureAwait(false);
        return (app, ControlApi.BoundAddress(app), run);
    }

    private static async Task<HttpStatusCode> PostDoneAsync(Uri address, string body)
    {
        using var client = new HttpClient();
        using var content = new StringContent(body, Encoding.UTF8, "text/plain");
        using var response = await client
            .PostAsync(new Uri(address, "/done/a"), content, CancellationToken.None)
            .ConfigureAwait(false);
        return response.StatusCode;
    }

    [Test]
    public async Task TheResultOfARunIsKeptToItsFirstTwoHundredCharacters()
    {
        var (app, address, run) = await StartedRunAsync(RunStateKind.Ready).ConfigureAwait(false);
        try
        {
            var status = await PostDoneAsync(address, new string('x', 5_000)).ConfigureAwait(false);

            await Assert.That(status).IsEqualTo(HttpStatusCode.NoContent);
            await Assert.That(run.ClientResult).IsEqualTo(new string('x', 200));
            await Assert.That(run.Done.Task.IsCompleted).IsTrue();
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task ABodyThatDeclaresMoreThanSixtyFourKibibytesIsRefusedAndTheRunStaysOpen()
    {
        var (app, address, run) = await StartedRunAsync(RunStateKind.Ready).ConfigureAwait(false);
        try
        {
            var status = await PostDoneAsync(address, new string('x', 64 * 1024 + 1))
                .ConfigureAwait(false);

            await Assert.That(status).IsEqualTo(HttpStatusCode.RequestEntityTooLarge);
            await Assert.That(run.ClientResult).IsNull();
            await Assert.That(run.Done.Task.IsCompleted).IsFalse();
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    [Arguments(RunStateKind.Pending)]
    [Arguments(RunStateKind.Starting)]
    [Arguments(RunStateKind.Done)]
    [Arguments(RunStateKind.TimedOut)]
    [Arguments(RunStateKind.Failed)]
    public async Task ARunThatIsNotReadyIsNotCompletedByADoneSignal(RunStateKind state)
    {
        var (app, address, run) = await StartedRunAsync(state).ConfigureAwait(false);
        try
        {
            var status = await PostDoneAsync(address, "done").ConfigureAwait(false);

            await Assert.That(status).IsEqualTo(HttpStatusCode.Conflict);
            await Assert.That(run.ClientResult).IsNull();
            await Assert.That(run.Done.Task.IsCompleted).IsFalse();
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task ASecondDoneSignalKeepsTheResultOfTheFirst()
    {
        var (app, address, run) = await StartedRunAsync(RunStateKind.Ready).ConfigureAwait(false);
        try
        {
            var first = await PostDoneAsync(address, "ok").ConfigureAwait(false);
            var second = await PostDoneAsync(address, "x").ConfigureAwait(false);

            await Assert.That(first).IsEqualTo(HttpStatusCode.NoContent);
            await Assert.That(second).IsEqualTo(HttpStatusCode.Conflict);
            await Assert.That(run.ClientResult).IsEqualTo("ok");
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }

    [Test]
    public async Task TheCertificateTheWindowServesHoldsNoPrivateKey()
    {
        var (app, address, _) = await StartedRunAsync(RunStateKind.Ready).ConfigureAwait(false);
        try
        {
            using var client = new HttpClient();
            var served = await client
                .GetStringAsync(new Uri(address, "/cert.pem"), CancellationToken.None)
                .ConfigureAwait(false);

            await Assert.That(CombinedPem).Contains("PRIVATE KEY");
            await Assert.That(served).Contains("BEGIN CERTIFICATE");
            await Assert.That(served).DoesNotContain("PRIVATE KEY");
        }
        finally
        {
            await app.StopAsync().ConfigureAwait(false);
        }
    }
}
