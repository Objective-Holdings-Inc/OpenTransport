// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class StructuredStringTests
{
    [Test]
    [Arguments("\"proto-a\", \"proto-b\"", "proto-a")]
    [Arguments("  \"only\"", "only")]
    [Arguments("\"a\\\"b\", \"c\"", "a\"b")]
    [Arguments("\"a\\\\b\"", "a\\b")]
    [Arguments("\"first\";q=1, \"second\"", "first")]
    public async Task ReadsTheFirstString(string field, string expected)
    {
        var read = StructuredString.TryReadFirst(field, out var value);

        await Assert.That(read).IsTrue();
        await Assert.That(value).IsEqualTo(expected);
    }

    [Test]
    [Arguments("")]
    [Arguments("token")]
    [Arguments("\"unterminated")]
    [Arguments("\"bad\\escape\"")]
    [Arguments("?1")]
    public async Task RefusesWhatIsNotAStringList(string field)
    {
        var read = StructuredString.TryReadFirst(field, out var value);

        await Assert.That(read).IsFalse();
        await Assert.That(value).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task QuotesAndEscapesAString()
    {
        await Assert.That(StructuredString.Quote("a\"b\\c")).IsEqualTo("\"a\\\"b\\\\c\"");
    }
}
