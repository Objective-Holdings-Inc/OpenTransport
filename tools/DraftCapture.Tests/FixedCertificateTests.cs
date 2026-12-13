// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class FixedCertificateTests
{
    // Each test writes into a folder the operating system names for this call alone (owner-only on Unix), so two
    // test processes, or two checkouts, never share a certificate path.
    [Test]
    public async Task WrittenCertificateLoadsWithTheSameHash()
    {
        var directory = Directory.CreateTempSubdirectory("ot-draftcapture-");
        try
        {
            using var created = TestCertificate.Create(TimeProvider.System, ["10.99.0.99"]);
            var (certificatePath, keyPath) = created.WritePemFiles(directory.FullName);
            using var loaded = TestCertificate.Load(certificatePath, keyPath);

            await Assert.That(loaded.GetSha256()).IsEquivalentTo(created.GetSha256());
            var publicText = await File.ReadAllTextAsync(certificatePath).ConfigureAwait(false);
            await Assert.That(publicText).DoesNotContain("PRIVATE KEY");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task PrivateKeyFileIsOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("ot-draftcapture-");
        try
        {
            using var created = TestCertificate.Create(TimeProvider.System, []);
            var (_, keyPath) = created.WritePemFiles(directory.FullName);

            await Assert
                .That(File.GetUnixFileMode(keyPath))
                .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task TwoCallsGetTwoFoldersAndTheCertificateOfOneNeverOverwritesTheOther()
    {
        var first = Directory.CreateTempSubdirectory("ot-draftcapture-");
        var second = Directory.CreateTempSubdirectory("ot-draftcapture-");
        try
        {
            using var one = TestCertificate.Create(TimeProvider.System, []);
            using var two = TestCertificate.Create(TimeProvider.System, []);
            var (firstPath, _) = one.WritePemFiles(first.FullName);
            var (secondPath, _) = two.WritePemFiles(second.FullName);

            await Assert.That(firstPath).IsNotEqualTo(secondPath);
            await Assert
                .That(await File.ReadAllTextAsync(firstPath).ConfigureAwait(false))
                .IsEqualTo(one.ExportPem());
            await Assert
                .That(await File.ReadAllTextAsync(secondPath).ConfigureAwait(false))
                .IsEqualTo(two.ExportPem());
        }
        finally
        {
            first.Delete(recursive: true);
            second.Delete(recursive: true);
        }
    }
}
