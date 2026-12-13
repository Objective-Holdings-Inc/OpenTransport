// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class CertificateIdentityTests
{
    [Test]
    public async Task TheSubjectIsNotTheSharedNameLocalhost()
    {
        using var created = TestCertificate.Create(TimeProvider.System, []);

        await Assert.That(created.Certificate.Subject).IsNotEqualTo("CN=localhost");
    }

    [Test]
    public async Task TwoRunsGetDifferentSubjectsDifferentUniqueNamesAndDifferentHashes()
    {
        using var first = TestCertificate.Create(TimeProvider.System, []);
        using var second = TestCertificate.Create(TimeProvider.System, []);

        await Assert.That(first.Certificate.Subject).IsNotEqualTo(second.Certificate.Subject);
        await Assert.That(first.Names[0]).IsNotEqualTo(second.Names[0]);
        await Assert
            .That(Convert.ToHexString(first.GetSha256()))
            .IsNotEqualTo(Convert.ToHexString(second.GetSha256()));
        await Assert.That(first.GetSpkiSha256()).IsNotEquivalentTo(second.GetSpkiSha256());
    }

    [Test]
    public async Task TheSubjectIsTheUniqueNameOfTheRunAndItIsOneOfTheCertificateNames()
    {
        using var created = TestCertificate.Create(TimeProvider.System, []);

        await Assert.That(created.Certificate.Subject).IsEqualTo("CN=" + created.Names[0]);
    }

    [Test]
    public async Task TheLoopbackNamesAndEveryRequestedNameStayInTheCertificateForBrowsers()
    {
        using var created = TestCertificate.Create(
            TimeProvider.System,
            ["10.99.0.99", "capture-host.example.test"]
        );

        await Assert
            .That(created.Names.Skip(1))
            .IsEquivalentTo([
                "localhost",
                "127.0.0.1",
                "::1",
                "10.99.0.99",
                "capture-host.example.test",
            ]);
    }

    [Test]
    public async Task ALoadedCertificateReportsTheNamesItWasCreatedWith()
    {
        var directory = Directory.CreateTempSubdirectory("ot-draftcapture-");
        try
        {
            using var created = TestCertificate.Create(TimeProvider.System, ["10.99.0.99"]);
            var (certificatePath, keyPath) = created.WritePemFiles(directory.FullName);
            using var loaded = TestCertificate.Load(certificatePath, keyPath);

            await Assert.That(loaded.Names).IsEquivalentTo(created.Names);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
