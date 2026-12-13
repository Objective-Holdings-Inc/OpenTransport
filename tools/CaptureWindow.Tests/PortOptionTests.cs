// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace CaptureWindow.Tests;

internal sealed class PortOptionTests
{
    // 192.0.2.0/24 is the documentation range: Parse only reads it and nothing here binds it.
    private static readonly string[] _required =
    [
        "--address",
        "192.0.2.10",
        "--capture-dll",
        "capture.dll",
        "--cert",
        "cert.pem",
        "--key",
        "cert.key",
        "--out",
        "out",
    ];

    [Test]
    public async Task WithoutPortFlagsEveryPortIsZeroSoTheOperatingSystemPicksIt()
    {
        var options = WindowOptions.Parse(_required);

        await Assert.That(options.QuicPort).IsEqualTo(0);
        await Assert.That(options.PagePort).IsEqualTo(0);
        await Assert.That(options.ControlPort).IsEqualTo(0);
    }

    [Test]
    public async Task APortFlagStillOverridesItsPortAndOnlyThatPort()
    {
        var options = WindowOptions.Parse([.. _required, "--quic-port", "50111"]);
        await Assert.That(options.QuicPort).IsEqualTo(50111);
        await Assert.That(options.PagePort).IsEqualTo(0);
        await Assert.That(options.ControlPort).IsEqualTo(0);

        options = WindowOptions.Parse([
            .. _required,
            "--page-port",
            "50112",
            "--control-port",
            "50113",
        ]);
        await Assert.That(options.QuicPort).IsEqualTo(0);
        await Assert.That(options.PagePort).IsEqualTo(50112);
        await Assert.That(options.ControlPort).IsEqualTo(50113);
    }
}
