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

namespace SlotsCheck.Tests;

internal sealed class GuardPathsTests
{
    private static string Lock(string built, params string[] guards) =>
        $"---\nlockVersion: 1\nbuilt: {built}\n---\n\n# Lock\n\n"
        + string.Join("\n", guards.Select(g => $"- Guard: {g}"))
        + "\n";

    private static string[] Check(string designLock, params (string Path, string Text)[] files)
    {
        var root = Directory.CreateTempSubdirectory("ot-guards-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "DESIGN-LOCK.md"), designLock);
            foreach (var (path, text) in files)
            {
                var full = Path.Combine(root.FullName, path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, text);
            }

            return [.. GuardPaths.Check(root.FullName)];
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task EveryGuardOfTheRealDesignLockResolves()
    {
        var root =
            SpecSet.FindRoot(AppContext.BaseDirectory)
            ?? throw new InvalidOperationException("no spec/slots.json above the test binary");

        await Assert.That(string.Join('\n', GuardPaths.Check(root))).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AGuardWhoseFileAndNameExistIsClean()
    {
        var findings = Check(
            Lock("true", "`vectors/a.json::golden`; `LICENSE.md::Source-Available`"),
            ("vectors/a.json", """{ "groups": [ { "id": "golden" } ] }"""),
            ("LICENSE.md", "Source-Available License")
        );

        await Assert.That(findings).IsEmpty();
    }

    [Test]
    public async Task ANameThatIsNotInTheExistingFileIsReportedWithItsLine()
    {
        var findings = Check(
            Lock("false", "`vectors/a.json::golden`", "`vectors/a.json::missing-group`"),
            ("vectors/a.json", """{ "groups": [ { "id": "golden" } ] }""")
        );

        await Assert.That(findings.Length).IsEqualTo(1);
        await Assert.That(findings[0]).StartsWith("DESIGN-LOCK.md:9:");
        await Assert
            .That(findings[0])
            .Contains("'missing-group' does not occur in 'vectors/a.json'");
    }

    [Test]
    public async Task ATokenIsWholeSoAnExtendedNameDoesNotResolveItsPrefix()
    {
        var findings = Check(
            Lock("true", "`vectors/a.json::golden`"),
            ("vectors/a.json", """{ "id": "golden-and-refusal" }""")
        );

        await Assert.That(findings.Length).IsEqualTo(1);
    }

    [Test]
    [Arguments("false", 0)]
    [Arguments("true", 1)]
    public async Task AMissingPathIsPlannedWhileNothingIsBuiltAndAFindingOnceItIs(
        string built,
        int expected
    )
    {
        var findings = Check(Lock(built, "`conformance/scenarios/later.json::x`"));

        await Assert.That(findings.Length).IsEqualTo(expected);
    }

    private static string[] CheckCleanRoot(bool trailingSeparator)
    {
        var root = Directory.CreateTempSubdirectory("ot-guards-");
        try
        {
            File.WriteAllText(
                Path.Combine(root.FullName, "DESIGN-LOCK.md"),
                Lock("true", "`vectors/a.json::golden`")
            );
            Directory.CreateDirectory(Path.Combine(root.FullName, "vectors"));
            File.WriteAllText(Path.Combine(root.FullName, "vectors", "a.json"), "\"golden\"");
            return
            [
                .. GuardPaths.Check(
                    trailingSeparator ? root.FullName + Path.DirectorySeparatorChar : root.FullName
                ),
            ];
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ARootResolvesTheSameGuardsWithOrWithoutATrailingSeparator(bool separator)
    {
        await Assert.That(CheckCleanRoot(separator)).IsEmpty();
    }

    [Test]
    public async Task ATestNameIsFoundInADirectoryOfCSharpFilesAndNotInBuildOutput()
    {
        var findings = Check(
            Lock("true", "`tools/T.Tests::Found`", "`tools/T.Tests::OnlyInBin`"),
            ("tools/T.Tests/A.cs", "public async Task Found() { }"),
            ("tools/T.Tests/bin/Debug/B.cs", "public async Task OnlyInBin() { }")
        );

        await Assert.That(findings.Length).IsEqualTo(1);
        await Assert.That(findings[0]).Contains("'OnlyInBin' does not occur in 'tools/T.Tests'");
    }

    [Test]
    public async Task WildcardsAndPlainWordsAreProseAndAreNotChecked()
    {
        var findings = Check(
            Lock("true", "the vectors `map.refuse.*`, `pending-owner` and `json`")
        );

        await Assert.That(findings).IsEmpty();
    }

    [Test]
    public async Task APathOutsideTheRepositoryIsReported()
    {
        var findings = Check(Lock("false", "`../outside.json::x`"));

        await Assert.That(findings.Length).IsEqualTo(1);
        await Assert.That(findings[0]).Contains("outside the repository");
    }

    [Test]
    public async Task ADesignLockWithNoBuiltKeyIsHeldToEveryPath()
    {
        var findings = Check("# Lock\n\n- Guard: `a/b.json::x`\n");

        await Assert.That(findings.Length).IsEqualTo(1);
    }
}
