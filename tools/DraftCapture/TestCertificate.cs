using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DraftCapture;

/// <summary>
/// A throwaway self-signed ECDSA P-256 certificate valid for 13 days, the shape browsers accept for
/// <c>serverCertificateHashes</c>. Generated in memory on every run; only the public part is written out.
/// </summary>
internal sealed class TestCertificate : IDisposable
{
    private TestCertificate(X509Certificate2 certificate)
    {
        Certificate = certificate;
    }

    public X509Certificate2 Certificate { get; }

    public byte[] GetSha256() => Certificate.GetCertHash(HashAlgorithmName.SHA256);

    public byte[] GetSpkiSha256() =>
        SHA256.HashData(Certificate.PublicKey.ExportSubjectPublicKeyInfo());

    public static TestCertificate Create(TimeProvider time, IEnumerable<string> extraNames)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        names.AddIpAddress(IPAddress.IPv6Loopback);
        foreach (var name in extraNames)
        {
            if (IPAddress.TryParse(name, out var address))
            {
                names.AddIpAddress(address);
            }
            else
            {
                names.AddDnsName(name);
            }
        }

        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true)
        );
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false)
        );

        var now = time.GetUtcNow();
        using var selfSigned = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(13));

        // Re-import so the private key is usable by the QUIC TLS stack.
        var certificate = X509CertificateLoader.LoadPkcs12(
            selfSigned.Export(X509ContentType.Pkcs12),
            null
        );
        return new TestCertificate(certificate);
    }

    public string ExportPem() => Certificate.ExportCertificatePem();

    public void Dispose() => Certificate.Dispose();
}
