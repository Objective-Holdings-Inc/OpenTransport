using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class ReadyFileTests
{
    [Test]
    public async Task TheReadyFileAppearsWholeAndLeavesNoPendingFileBehind()
    {
        var directory = Directory.CreateTempSubdirectory("ot-draftcapture-");
        try
        {
            var path = Path.Combine(directory.FullName, "run-ready.json");
            var ready = new ReadyInfo
            {
                QuicPort = 50555,
                HttpPort = 50556,
                PageScheme = "http",
                CertSha256Hex = "00",
                CertSha256Base64 = "AA==",
                SpkiSha256Base64 = "AA==",
                CertPemPath = "run-server-cert.pem",
            };

            await ready.WriteAsync(path).ConfigureAwait(false);

            using var document = JsonDocument.Parse(
                await File.ReadAllTextAsync(path).ConfigureAwait(false)
            );
            await Assert
                .That(document.RootElement.GetProperty("quicPort").GetInt32())
                .IsEqualTo(50555);
            await Assert
                .That(document.RootElement.GetProperty("httpPort").GetInt32())
                .IsEqualTo(50556);
            await Assert
                .That(Directory.EnumerateFileSystemEntries(directory.FullName).Single())
                .IsEqualTo(path);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
