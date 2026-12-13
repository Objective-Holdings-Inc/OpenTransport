// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using OpenTransport.Validation;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>The OT-OAS-001 findings: a leaf fault reports, an applicator summary reports only when nothing below it does.</summary>
internal sealed class OpenApiFindingsTests
{
    private static readonly List<string> Leaves =
    [
        "/paths/~1a/get/parameters/0",
        "/paths/~1b",
        "/x/y",
    ];

    [Test]
    [Arguments("/paths/~1a/get/parameters/0", true)]
    [Arguments("/paths/~1a/get", true)]
    [Arguments("/paths/~1a", true)]
    [Arguments("/paths", true)]
    [Arguments("", true)]
    [Arguments("/paths/~1a/get/parameters/1", false)]
    [Arguments("/paths/~1a/get/parameters/0/schema", false)]
    [Arguments("/x/y-z", false)]
    [Arguments("/x", true)]
    [Arguments("/x/yy", false)]
    public async Task AnApplicatorFailureIsASummaryOnlyWhenALeafFaultIsAtOrBelowItsPlace(
        string place,
        bool summary
    )
    {
        var sorted = new List<string>(Leaves);
        sorted.Sort(StringComparer.Ordinal);

        await Assert.That(OpenApiValidator.HoldsAtOrBelow(sorted, place)).IsEqualTo(summary);
    }

    [Test]
    public async Task NoLeafFaultAnywhereKeepsEveryApplicatorSummary()
    {
        // a refused document always reports something: with no leaf, the summary is the finding
        await Assert.That(OpenApiValidator.HoldsAtOrBelow([], string.Empty)).IsFalse();
        await Assert.That(OpenApiValidator.HoldsAtOrBelow([], "/a")).IsFalse();
    }

    [Test]
    public async Task ASummaryIsKeptAtEveryPlaceWhoseApplicatorNoLeafFaultIsUnder()
    {
        // both parameters meet the same oneOf of the schema, so the evaluation path of the summary of each is the same:
        // the leaf fault of the second parameter is a fault of another keyword, not under that oneOf, and only the place in
        // the document says which summary a leaf explains
        const string Document = """
            {"openapi":"3.2.0","info":{"title":"t","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"description":"ok"}},"parameters":[
              {"name":"p","in":"query","schema":{"type":"string"},"content":{"application/json":{"schema":{"type":"string"}}}},
              {"name":"q","in":"nowhere"}]}}}}
            """;

        var findings = new SpecValidator(new ValidationOptions { IncludeLineColumn = false })
            .Validate(Document)
            .Findings;

        foreach (var parameter in new[] { "0", "1" })
        {
            await Assert
                .That(
                    findings.Any(f =>
                        f.Path == $"/paths/~1a/get/parameters/{parameter}"
                        && f.Message.StartsWith("oneOf:", StringComparison.Ordinal)
                    )
                )
                .IsTrue();
        }

        await Assert.That(findings.Any(f => f.Path == "/paths/~1a/get/parameters/1/in")).IsTrue();
    }
}
