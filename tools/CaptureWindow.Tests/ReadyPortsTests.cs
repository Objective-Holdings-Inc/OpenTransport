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

            var ports = RunPorts.Read(readyFile);

            await Assert.That(ports.Quic).IsEqualTo(50555);
            await Assert.That(ports.Page).IsEqualTo(50556);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task AReadyFileWithoutAPortIsAFaultNotAZero()
    {
        var directory = Directory.CreateTempSubdirectory("ot-capturewindow-");
        try
        {
            var readyFile = Path.Combine(directory.FullName, "run-ready.json");
            await File.WriteAllTextAsync(readyFile, "{\"quicPort\":50555}").ConfigureAwait(false);

            await Assert.That(() => RunPorts.Read(readyFile)).Throws<KeyNotFoundException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
