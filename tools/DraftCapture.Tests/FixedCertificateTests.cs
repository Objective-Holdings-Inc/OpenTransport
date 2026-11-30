using System;
using System.IO;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class FixedCertificateTests
{
    [Test]
    public async Task WrittenCertificateLoadsWithTheSameHash()
    {
        var directory = Path.Combine(
            AppContext.BaseDirectory,
            "fixed-cert-" + Guid.NewGuid().ToString("N")
        );
        try
        {
            using var created = TestCertificate.Create(TimeProvider.System, ["10.99.0.99"]);
            var (certificatePath, keyPath) = created.WritePemFiles(directory);
            using var loaded = TestCertificate.Load(certificatePath, keyPath);

            await Assert.That(loaded.GetSha256()).IsEquivalentTo(created.GetSha256());
            var publicText = await File.ReadAllTextAsync(certificatePath).ConfigureAwait(false);
            await Assert.That(publicText).DoesNotContain("PRIVATE KEY");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task PrivateKeyFileIsOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Path.Combine(
            AppContext.BaseDirectory,
            "fixed-cert-" + Guid.NewGuid().ToString("N")
        );
        try
        {
            using var created = TestCertificate.Create(TimeProvider.System, []);
            var (_, keyPath) = created.WritePemFiles(directory);

            await Assert
                .That(File.GetUnixFileMode(keyPath))
                .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
