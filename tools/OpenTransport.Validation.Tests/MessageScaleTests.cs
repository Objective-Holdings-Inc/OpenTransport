// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Text.Json.Nodes;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// A message that quotes the text of another element costs what it keeps of that text: many findings that name one long
/// text do not copy it for each of them, and the message is the one that the whole text gives.
/// </summary>
internal sealed class MessageScaleTests
{
    // fewer than ValidationOptions.MaxFindings, so that every finding is made
    private const int FINDINGS = 900;

    /// <summary>The length of the text that every finding names: a copy of it for each finding is 90 MB.</summary>
    private const int LONG_TEXT = 50_000;

    private const long MAX_EXTRA_BYTES = 16L * 1024 * 1024;

    private static readonly SpecValidator Validator = new(new ValidationOptions { IncludeLineColumn = false });

    private static long Bytes(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>What the long text adds to the bytes of a check, after a first run that warms it up.</summary>
    private static long Extra(Action<string> check)
    {
        check("A");
        return Bytes(() => check(new string('A', LONG_TEXT))) - Bytes(() => check("A"));
    }

    private static List<Finding> MountFindings(string firstMount)
    {
        var services = Enumerable
            .Range(0, FINDINGS + 1)
            .Select(i => $$"""{"id":"s{{i}}","mount":"{{(i == 0 ? firstMount : "{p}")}}","hubs":[],"operations":[]}""");
        var catalog = JsonNode.Parse($$"""{"types":[],"services":[{{string.Join(',', services)}}]}""")!.AsObject();
        var findings = new List<Finding>();
        new ServiceRules(catalog, new TypeRules(CatalogModel.Read(catalog), findings), findings, 0).Run();
        return findings;
    }

    private static List<Finding> TemplateFindings(string parameter)
    {
        var members = Enumerable
            .Range(0, FINDINGS)
            .Select(i => $$"""{"name":"m{{i}}","type":"T<int32>","position":{{i}}}""");
        var catalog = JsonNode
            .Parse(
                $$"""{"types":[{"name":"T","entry":"object","parameters":["{{parameter}}"],"members":[{{string.Join(',', members)}}]}],"services":[]}"""
            )!
            .AsObject();
        var findings = new List<Finding>();
        new TypeRules(CatalogModel.Read(catalog), findings).Run();
        return findings;
    }

    private static List<Finding> OperationIdFindings(string firstPath)
    {
        var paths = Enumerable
            .Range(0, FINDINGS)
            .Select(i => $"\"/p{i}\":")
            .Prepend($"\"/{firstPath}\":")
            .Select(path => path + """{"get":{"operationId":"x"}}""");
        var text =
            """{"openapi":"3.2.0","info":{"title":"t","version":"1"},"paths":{""" + string.Join(',', paths) + "}}";
        return [.. Validator.Validate(text).Findings.Where(f => f.Code == "duplicate-operation-id")];
    }

    private static IReadOnlyList<Finding> DtoFindings(string firstName)
    {
        var schemas = Enumerable
            .Range(0, FINDINGS)
            .Select(i => $"\"s{i}\":" + """{"title":"D","type":"string"}""")
            .Prepend($"\"{firstName}\":" + """{"title":"D","type":"object"}""");
        return MergedDocumentRules.CheckMergedOpenApi(
            """{"components":{"schemas":{""" + string.Join(',', schemas) + "}}}"
        );
    }

    [Test]
    public async Task ManyMountsThatCollideWithOneLongMountDoNotCopyIt()
    {
        await Assert.That(Extra(name => _ = MountFindings($"{{a{name}}}"))).IsLessThan(MAX_EXTRA_BYTES);

        var first = $"{{a{new string('A', LONG_TEXT)}}}";
        var collisions = MountFindings(first).Where(f => f.Code == "duplicate-mount").ToList();
        await Assert.That(collisions.Count).IsEqualTo(FINDINGS);
        await Assert
            .That(collisions[0])
            .IsEqualTo(
                new Finding(
                    "duplicate-mount",
                    "/services/1/mount",
                    $"the mount '{{p}}' collides with the mount '{first}' of /services/0 on the route '{{p}}', compared without regard to case: the server cannot route two services to one endpoint (OT-CAT-070)"
                )
            );
    }

    [Test]
    public async Task ManyNonRegularUsesOfOneTemplateDoNotCopyItsParameters()
    {
        await Assert.That(Extra(name => _ = TemplateFindings(name))).IsLessThan(MAX_EXTRA_BYTES);

        var parameter = new string('A', LONG_TEXT);
        var uses = TemplateFindings(parameter).Where(f => f.Code == "non-regular-generic").ToList();
        await Assert.That(uses.Count).IsEqualTo(FINDINGS);
        await Assert
            .That(uses[0])
            .IsEqualTo(
                new Finding(
                    "non-regular-generic",
                    "/types/0/members/0/type",
                    $"'T' names 'T<int32>' on a path back to itself with arguments other than its own parameters <{parameter}>: closing it would never end (OT-CAT-022)"
                )
            );
    }

    [Test]
    public async Task ManyOperationsWithOneOperationIdDoNotCopyTheFirstPath()
    {
        await Assert.That(Extra(name => _ = OperationIdFindings(name))).IsLessThan(MAX_EXTRA_BYTES);

        var findings = OperationIdFindings(new string('A', LONG_TEXT));
        await Assert.That(findings.Count).IsEqualTo(FINDINGS);
        await Assert
            .That(findings[0].Message)
            .IsEqualTo(
                $"the operationId 'x' is already used at /paths/~1{new string('A', 55)}... (50025 UTF-16 code units) (OT-OAS-002)"
            );
    }

    [Test]
    public async Task ManySchemasWithOneTitleDoNotCopyTheNameOfTheFirst()
    {
        await Assert.That(Extra(name => _ = DtoFindings(name))).IsLessThan(MAX_EXTRA_BYTES);

        var findings = DtoFindings(new string('A', LONG_TEXT));
        await Assert.That(findings.Count).IsEqualTo(FINDINGS);
        await Assert
            .That(findings[0].Message)
            .IsEqualTo(
                $"DTO 'D' at /components/schemas/s0 has a different shape than /components/schemas/{new string('A', 44)}... (50020 UTF-16 code units) (OT-OAS-020)"
            );
    }

    [Test]
    public async Task AMessageOfPartsIsTheMessageOfItsWholeText()
    {
        // the pairs stand at both cuts, and each split puts the end of a part at another place in the head or in the tail
        const string PAIR = "\ud83d\ude00";
        string[] texts =
        [
            string.Empty,
            new string('a', Finding.MAX_MESSAGE_LENGTH),
            new string('a', 831) + PAIR + new string('b', 400),
            new string('a', 1_000) + PAIR + new string('b', 127),
            new string('a', 5_000) + " (OT-CAT-070)",
        ];
        var wrong = new List<string>();
        foreach (var text in texts)
        {
            var whole = new Finding("schema", string.Empty, text).Message;
            for (var first = 0; first <= text.Length; first += 13)
            {
                var second = first + ((text.Length - first) / 2);
                if (Finding.Capped(text[..first], text[first..second], string.Empty, text[second..]) != whole)
                {
                    wrong.Add($"{text.Length} at {first}");
                }
            }
        }

        await Assert.That(string.Join("\n", wrong)).IsEqualTo(string.Empty);
    }
}
