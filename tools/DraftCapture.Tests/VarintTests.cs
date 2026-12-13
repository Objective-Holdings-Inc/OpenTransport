// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class VarintTests
{
    // RFC 9000 appendix A.1 sample encodings.
    [Test]
    [Arguments("c2197c5eff14e88c", 151_288_809_941_952_652L, 8)]
    [Arguments("9d7f3e7d", 494_878_333L, 4)]
    [Arguments("7bbd", 15_293L, 2)]
    [Arguments("25", 37L, 1)]
    // A non-shortest encoding of 37 is legal in QUIC and must read as 37.
    [Arguments("4025", 37L, 2)]
    public async Task ReadsRfcSamples(string hex, long expected, int expectedLength)
    {
        var read = Varint.TryRead(Convert.FromHexString(hex), out var value, out var consumed);

        await Assert.That(read).IsTrue();
        await Assert.That(value).IsEqualTo(expected);
        await Assert.That(consumed).IsEqualTo(expectedLength);
    }

    [Test]
    [Arguments(0L, 1)]
    [Arguments(63L, 1)]
    [Arguments(64L, 2)]
    [Arguments(16_383L, 2)]
    [Arguments(16_384L, 4)]
    [Arguments(1_073_741_823L, 4)]
    [Arguments(1_073_741_824L, 8)]
    [Arguments(Varint.MAX_VALUE, 8)]
    public async Task WritesTheShortestFormAndRoundTrips(long value, int expectedLength)
    {
        Span<byte> buffer = stackalloc byte[8];

        var written = Varint.Write(buffer, value);
        var read = Varint.TryRead(buffer[..written], out var decoded, out var consumed);

        await Assert.That(written).IsEqualTo(expectedLength);
        await Assert.That(read).IsTrue();
        await Assert.That(decoded).IsEqualTo(value);
        await Assert.That(consumed).IsEqualTo(written);
    }

    [Test]
    [Arguments("")]
    [Arguments("40")]
    [Arguments("80ffd2")]
    [Arguments("c2197c5eff14e8")]
    public async Task RefusesTruncatedInput(string hex)
    {
        var read = Varint.TryRead(Convert.FromHexString(hex), out _, out var consumed);

        await Assert.That(read).IsFalse();
        await Assert.That(consumed).IsEqualTo(0);
    }

    [Test]
    public async Task RefusesValuesOutsideTheSixtyTwoBitRange()
    {
        await Assert
            .That(() => Varint.GetLength(Varint.MAX_VALUE + 1))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Varint.GetLength(-1)).Throws<ArgumentOutOfRangeException>();
    }
}
