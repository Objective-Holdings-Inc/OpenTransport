// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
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
            "unused certificate text",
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
}
