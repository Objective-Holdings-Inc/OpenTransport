// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DraftCapture;

/// <summary>
/// A throwaway self-signed ECDSA P-256 certificate valid for 13 days, the shape browsers accept for
/// <c>serverCertificateHashes</c>. Generated in memory on every run; only the public part is written out.
/// </summary>
/// <remarks>
/// The subject and the first name are unique to the run (<c>ot-capture-&lt;guid&gt;.invalid</c>), so two runs on one
/// machine, in two checkouts, never present the same identity. The loopback names <c>localhost</c>, <c>127.0.0.1</c>
/// and <c>::1</c> stay in the name list because a same-machine browser page connects to them; they are dev-only names
/// of a certificate that is generated per run and never committed, and trust still rests on its SHA-256.
/// </remarks>
internal sealed class TestCertificate : IDisposable
{
    private TestCertificate(X509Certificate2 certificate)
    {
        Certificate = certificate;
    }

    public X509Certificate2 Certificate { get; }

    /// <summary>
    /// Every name the certificate holds, the run's unique name first, as the certificate itself lists them.
    /// </summary>
    public IReadOnlyList<string> Names
    {
        get
        {
            var raw =
                Certificate.Extensions["2.5.29.17"]
                ?? throw new InvalidOperationException(
                    "The certificate has no subject alternative name."
                );
            var extension = new X509SubjectAlternativeNameExtension(raw.RawData, raw.Critical);
            return
            [
                .. extension.EnumerateDnsNames(),
                .. extension.EnumerateIPAddresses().Select(a => a.ToString()),
            ];
        }
    }

    public byte[] GetSha256() => Certificate.GetCertHash(HashAlgorithmName.SHA256);

    public byte[] GetSpkiSha256() =>
        SHA256.HashData(Certificate.PublicKey.ExportSubjectPublicKeyInfo());

    public static TestCertificate Create(TimeProvider time, IEnumerable<string> extraNames)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var runName = "ot-capture-" + Guid.NewGuid().ToString("N") + ".invalid";
        var request = new CertificateRequest("CN=" + runName, key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(runName);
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

        return new TestCertificate(Reimport(selfSigned));
    }

    /// <summary>
    /// Loads a certificate and private key written earlier by <see cref="WritePemFiles"/>, so one certificate
    /// serves a whole capture window and a client only has to trust it once.
    /// </summary>
    public static TestCertificate Load(string certificatePemPath, string keyPemPath)
    {
        using var pem = X509Certificate2.CreateFromPemFile(certificatePemPath, keyPemPath);
        return new TestCertificate(Reimport(pem));
    }

    /// <summary>
    /// Re-imports the certificate so its private key is usable by the QUIC TLS stack. The key is marked exportable,
    /// because <see cref="WritePemFiles"/> exports it: the Windows and macOS key stores refuse that for a key
    /// imported with the default flags, while Linux does not distinguish.
    /// </summary>
    private static X509Certificate2 Reimport(X509Certificate2 certificate) =>
        X509CertificateLoader.LoadPkcs12(
            certificate.Export(X509ContentType.Pkcs12),
            null,
            X509KeyStorageFlags.Exportable
        );

    /// <summary>
    /// Writes <c>capture-cert.pem</c> (public) and <c>capture-cert.key</c> (private, owner read and write only)
    /// into <paramref name="directory"/> and returns both paths. The key is never part of any capture or ready file.
    /// </summary>
    public (string CertificatePath, string KeyPath) WritePemFiles(string directory)
    {
        Directory.CreateDirectory(directory);
        var certificatePath = Path.Combine(directory, "capture-cert.pem");
        var keyPath = Path.Combine(directory, "capture-cert.key");
        File.WriteAllText(certificatePath, ExportPem());
        using var key =
            Certificate.GetECDsaPrivateKey()
            ?? throw new InvalidOperationException("The certificate has no ECDSA private key.");
        // Create the file empty and restrict it before the private key is written into it.
        File.WriteAllText(keyPath, string.Empty);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.WriteAllText(keyPath, key.ExportPkcs8PrivateKeyPem());

        return (certificatePath, keyPath);
    }

    public string ExportPem() => Certificate.ExportCertificatePem();

    public void Dispose() => Certificate.Dispose();
}
