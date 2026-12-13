// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DraftCapture;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace CaptureWindow.Tests;

internal sealed class ReadyPortsTests
{
    [Test]
    public async Task TheWindowReadsThePortsOfTheReadyFileDraftCaptureWrites()
    {
        var directory = Directory.CreateTempSubdirectory("ot-capturewindow-");
        try
        {
            var readyFile = Path.Combine(directory.FullName, "run-ready.json");
            var ready = new ReadyInfo
            {
                QuicPort = 50555,
                HttpPort = 50556,
                PageScheme = "https",
                CertSha256Hex = "00",
                CertSha256Base64 = "AA==",
                SpkiSha256Base64 = "AA==",
                CertPemPath = "unused.pem",
            };
            await ready.WriteAsync(readyFile).ConfigureAwait(false);

            var read = RunPorts.TryRead(readyFile, out var ports, out var fault);

            await Assert.That(read).IsTrue();
            await Assert.That(fault).IsEqualTo(string.Empty);
            await Assert.That(ports.Quic).IsEqualTo(50555);
            await Assert.That(ports.Page).IsEqualTo(50556);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task AReadyFileThatCannotBeReadIsAFaultWithItsReasonNotAnException()
    {
        var directory = Directory.CreateTempSubdirectory("ot-capturewindow-");
        try
        {
            var missing = Path.Combine(directory.FullName, "gone-ready.json");
            var notAFile = directory.FullName;

            var missingRead = RunPorts.TryRead(missing, out _, out var missingFault);
            var directoryRead = RunPorts.TryRead(notAFile, out _, out var directoryFault);

            await Assert.That(missingRead).IsFalse();
            await Assert.That(missingFault).IsNotEmpty();
            await Assert.That(directoryRead).IsFalse();
            await Assert.That(directoryFault).IsNotEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    [Arguments("{\"quicPort\":50555}")]
    [Arguments("{\"quicPort\":50555,\"httpPort\":\"50556\"}")]
    [Arguments("{\"quicPort\":50555,\"httpPort\":99999999999}")]
    [Arguments("[]")]
    [Arguments("{\"quicPort\":50555,")]
    [Arguments("")]
    public async Task AReadyFileThatIsBadIsAFaultWithItsReasonNotAZero(string text)
    {
        var directory = Directory.CreateTempSubdirectory("ot-capturewindow-");
        try
        {
            var readyFile = Path.Combine(directory.FullName, "run-ready.json");
            await File.WriteAllTextAsync(readyFile, text).ConfigureAwait(false);

            var read = RunPorts.TryRead(readyFile, out var ports, out var fault);

            await Assert.That(read).IsFalse();
            await Assert.That(ports).IsEqualTo(default(RunPorts));
            await Assert.That(fault).IsNotEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
