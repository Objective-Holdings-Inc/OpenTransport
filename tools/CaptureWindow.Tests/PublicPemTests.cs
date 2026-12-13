using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace CaptureWindow.Tests;

internal sealed class PublicPemTests
{
    [Test]
    public async Task ACombinedPemIsServedAsItsCertificateAlone()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=capture", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(1)
        );
        var combined = certificate.ExportCertificatePem() + "\n" + key.ExportPkcs8PrivateKeyPem();

        var served = DraftCaptureRun.PublicPemOf(combined);

        await Assert.That(served).Contains("BEGIN CERTIFICATE");
        await Assert.That(served).DoesNotContain("PRIVATE KEY");
        await Assert
            .That(DraftCaptureRun.HashOf(served))
            .IsEqualTo(DraftCaptureRun.HashOf(certificate.ExportCertificatePem()));
    }
}
