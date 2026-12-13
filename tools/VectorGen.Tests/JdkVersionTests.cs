// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace VectorGen.Tests;

/// <summary>The binary16 cross-check calls <c>Float.floatToFloat16</c>, which exists from JDK 20.</summary>
internal sealed class JdkVersionTests
{
    [Test]
    [Arguments("javac 20\n")]
    [Arguments("javac 21.0.13.1\n")]
    [Arguments("javac 25-ea\n")]
    public async Task AJdkOfTwentyOrNewerPasses(string output)
    {
        await Assert.That(() => Oracles.RequireJdk(output)).ThrowsNothing();
    }

    [Test]
    [Arguments("javac 19.0.2\n")]
    [Arguments("javac 17.0.21.1\n")]
    [Arguments("javac 11\n")]
    [Arguments("javac 1.8.0_292\n")]
    [Arguments("")]
    [Arguments("javac: command output nobody can read\n")]
    public async Task AnOlderJdkOrNoVersionFailsWithAMessageThatNamesTheRequiredVersion(
        string output
    )
    {
        await Assert
            .That(() => Oracles.RequireJdk(output))
            .Throws<InvalidOperationException>()
            .WithMessageContaining("JDK 20 or newer", StringComparison.Ordinal);
    }
}
