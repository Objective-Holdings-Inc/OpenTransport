// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace SlotsCheck.Tests;

/// <summary>
/// The guards of DESIGN-LOCK.md that are properties of the vector files or of the workflow files, each held by a test
/// that fails when the property is gone, not by a marker word that stays in a file after the property is removed.
/// </summary>
internal sealed class DesignLockGuardTests
{
    private static readonly string Root =
        SpecSet.FindRoot(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("no spec/slots.json above the test binary");

    private static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    private static JsonObject Manifest => JsonNode.Parse(Read("vectors/manifest.json"))!.AsObject();

    private static IEnumerable<JsonObject> Cases(string file) =>
        JsonNode.Parse(Read("vectors/" + file))!["cases"]!.AsArray().Select(c => c!.AsObject());

    /// <summary>The files of the lock, the group each carries in the manifest and the kinds each must refuse: D4, D11, D12, D18.</summary>
    public static IEnumerable<(string File, string Group, string Kinds)> GuardGroups() =>
        [
            (
                "wire.json",
                "refusal-vectors",
                "boolean,bytes,date,datetime,list,map,nullable,string,time,uri,uuid"
            ),
            ("decimal.json", "golden-and-refusal", "decimal128,decimal32,decimal64"),
            (
                "ieee.json",
                "golden-and-refusal",
                "binary128,binary16,binary32,binary64,duration,int128,int16,int32,int64,int8,uint128,uint16,uint32,uint64,uint8"
            ),
            (
                "json-numbers.json",
                "golden-and-refusal",
                "binary128,binary16,binary32,binary64,decimal128,decimal32,decimal64,duration,int128,int16,int32,int64,int8,uint128,uint16,uint32,uint64,uint8"
            ),
        ];

    [Test]
    [MethodDataSource(nameof(GuardGroups))]
    public async Task TheManifestHoldsTheGuardGroupOfTheDesignLockAndTheFileRefusesEveryKind(
        string file,
        string group,
        string kinds
    )
    {
        var entry = Manifest["files"]!
            .AsArray()
            .Select(f => f!.AsObject())
            .Single(f => (string)f["file"]! == file);
        var groups = entry["guards"]!.AsArray().Select(g => (string)g!).ToList();
        var held = Cases(file)
            .Select(c => (string)c["kind"]!)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        var refused = Cases(file)
            .Where(c => (string)c["expect"]! == "refuse")
            .Select(c => (string)c["kind"]!)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        await Assert.That(groups).Contains(group);
        await Assert.That(string.Join(',', held)).IsEqualTo(kinds);
        await Assert.That(string.Join(',', refused)).IsEqualTo(kinds);
    }

    [Test]
    [Arguments("int8")]
    [Arguments("int16")]
    [Arguments("int32")]
    [Arguments("int64")]
    [Arguments("uint8")]
    [Arguments("uint16")]
    [Arguments("uint32")]
    [Arguments("uint64")]
    [Arguments("duration")]
    public async Task TheIeeeVectorsRefuseEveryOtherFormOfAnInteger(string kind)
    {
        // D18: the one form; each integer kind has a refusal of the long form, of the out of range value and of the other token
        var reasons = Cases("ieee.json")
            .Where(c => (string)c["expect"]! == "refuse" && (string)c["kind"]! == kind)
            .Select(c => (string?)c["reason"])
            .ToHashSet(StringComparer.Ordinal);

        await Assert.That(reasons).Contains("non-shortest");
        await Assert.That(reasons).Contains("range");
        await Assert.That(reasons).Contains("wrong-type");
    }

    // The four workflow files, byte for byte; a constant ends where the last line of its file ends, and the file ends with a
    // line feed. Changing a workflow, a comment included, is changing the guard of design lock D5 and D6 and is done here, in
    // the same change: a comment line inside a `run` block is part of the script, and an expression in it is run.
    private const string CI_WORKFLOW = """
name: ci
on:
  push:
    branches: [main, beta, production]
  pull_request:
permissions:
  contents: read
concurrency:
  group: ci-${{ github.ref }}
  cancel-in-progress: true
jobs:
  build-test:
    strategy:
      fail-fast: false
      matrix:
        os: [ubuntu-latest, windows-latest, macos-latest]
    runs-on: ${{ matrix.os }}
    timeout-minutes: 60
    env:
      HAS_TERMS: ${{ secrets.BANNED_TERMS != '' }}
    steps:
      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
        with:
          fetch-depth: 0
          persist-credentials: false
          ref: ${{ github.event.pull_request.head.sha || github.sha }}
      - uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
        with:
          global-json-file: global.json
      # The vector generator cross-checks (VectorGen.Tests) need JDK 20 or newer (Float.floatToFloat16) and GCC with
      # libquadmath; the runner images' default JDK is older on some systems, and on macOS gcc is Apple clang.
      - uses: actions/setup-java@d1374f8ac74474200d16ef8ecee22c7ae7a51880 # v6.3.0
        with:
          distribution: temurin
          java-version: '21'
      - name: GCC with libquadmath (macOS)
        if: ${{ matrix.os == 'macos-latest' }}
        run: |
          set -euo pipefail
          brew install gcc
          gcc_bin="$(ls "$(brew --prefix gcc)"/bin/gcc-[0-9]* | head -n 1)"
          echo "VECTORGEN_GCC=$gcc_bin" >> "$GITHUB_ENV"
      - name: Restore tools
        run: dotnet tool restore
      - name: Format check
        run: dotnet csharpier check .
      - name: Commit email
        if: ${{ matrix.os == 'ubuntu-latest' }}
        run: |
          set -euo pipefail
          # Authors are always noreply@objective.holdings. Committers are noreply@objective.holdings, or
          # noreply@github.com for the merge commits GitHub creates in the web interface.
          authors="$(git log --format='%ae')"
          committers="$(git log --format='%ce')"
          if [ -z "$authors" ] || [ -z "$committers" ]; then
            echo "no commits found to check" >&2
            exit 1
          fi
          bad_author="$(printf '%s\n' "$authors" | grep -cvxF 'noreply@objective.holdings' || true)"
          bad_committer="$(printf '%s\n' "$committers" | grep -cvxF -e 'noreply@objective.holdings' -e 'noreply@github.com' || true)"
          if [ "$bad_author" != 0 ] || [ "$bad_committer" != 0 ]; then
            echo "author email must be noreply@objective.holdings; committer email must be noreply@objective.holdings or noreply@github.com" >&2
            echo "commits with another author email: $bad_author; with another committer email: $bad_committer" >&2
            exit 1
          fi
      - name: Banned packages self-test
        run: dotnet Scripts/BannedTerms.cs self-test
      - name: Banned packages
        run: dotnet Scripts/BannedTerms.cs packages
      - name: Banned terms
        if: ${{ matrix.os == 'ubuntu-latest' && env.HAS_TERMS == 'true' }}
        env:
          OT_BANNED_TERMS: ${{ secrets.BANNED_TERMS }}
        run: dotnet Scripts/BannedTerms.cs
      - name: Banned terms (skipped, the pattern is not available)
        if: ${{ matrix.os == 'ubuntu-latest' && env.HAS_TERMS != 'true' }}
        run: echo "::notice::The banned-terms scan was skipped because the BANNED_TERMS secret is not available to this run (a pull request from a fork)."
      - name: Build
        if: ${{ hashFiles('*.slnx', '*.sln') != '' }}
        run: dotnet build --configuration Release
      - name: Test
        if: ${{ hashFiles('*.slnx', '*.sln') != '' }}
        run: dotnet test --configuration Release --no-build
""";

    private const string NIGHTLY_WORKFLOW = """
name: nightly
# Placeholder for the long jobs (mutation tests, soak, fuzz). Each job is added with the code it covers.
on:
  schedule:
    - cron: "17 3 * * *"
  workflow_dispatch:
permissions:
  contents: read
jobs:
  noop:
    runs-on: ubuntu-latest
    steps:
      - run: echo "no nightly jobs defined yet"
""";

    private const string RELEASE_BETA_WORKFLOW = """
name: release-beta
# Runs on every push to the beta branch. Computes X.Y.Z-beta.N where X.Y.Z is the VERSION file and N is
# the next number after the highest existing vX.Y.Z-beta.* tag, packs, tags the commit and creates the GitHub
# prerelease with the packed files attached. It publishes to no package registry: the spec packages
# (OpenTransport.Validation, OpenTransport.Validation.Testing) are published only by the release train of
# the OpenTransport.NET repository.
on:
  push:
    branches: [beta]
permissions:
  contents: write
jobs:
  release:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
        with:
          fetch-depth: 0
      - uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json
      - name: Compute version
        id: version
        run: |
          base="$(tr -d '[:space:]' < VERSION)"
          last="$(git tag --list "v${base}-beta.*" | sed 's/.*-beta\.//' | sort -n | tail -1)"
          next=$(( ${last:-0} + 1 ))
          echo "version=${base}-beta.${next}" >> "$GITHUB_OUTPUT"
      - name: Pack
        if: ${{ hashFiles('*.slnx', '*.sln') != '' }}
        run: dotnet pack --configuration Release -p:Version=${{ steps.version.outputs.version }} --output artifacts
      - name: Tag and release
        env:
          GH_TOKEN: ${{ github.token }}
        run: |
          tag="v${{ steps.version.outputs.version }}"
          git tag "$tag"
          git push origin "$tag"
          if compgen -G "artifacts/*" > /dev/null; then
            gh release create "$tag" --prerelease --generate-notes artifacts/*
          else
            gh release create "$tag" --prerelease --generate-notes
          fi
""";

    private const string RELEASE_PRODUCTION_WORKFLOW = """
name: release-production
# Runs on every push to the production branch. Beta is always promoted: the pushed commit must already
# carry a vX.Y.Z-beta.N tag, or the job fails. Tags X.Y.Z (the VERSION file) on that commit and creates the
# GitHub release with the packed files attached. It publishes to no package registry: the spec packages
# (OpenTransport.Validation, OpenTransport.Validation.Testing) are published only by the release train of
# the OpenTransport.NET repository.
on:
  push:
    branches: [production]
permissions:
  contents: write
jobs:
  release:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
        with:
          fetch-depth: 0
      - uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json
      - name: Require a beta tag on this commit
        run: |
          base="$(tr -d '[:space:]' < VERSION)"
          if ! git tag --points-at HEAD | grep -qE "^v${base//./\\.}-beta\.[0-9]+$"; then
            echo "production must be promoted from a beta commit: no v${base}-beta.N tag on HEAD" >&2
            exit 1
          fi
      - name: Pack
        if: ${{ hashFiles('*.slnx', '*.sln') != '' }}
        run: dotnet pack --configuration Release -p:Version="$(tr -d '[:space:]' < VERSION)" --output artifacts
      - name: Tag and release
        env:
          GH_TOKEN: ${{ github.token }}
        run: |
          tag="v$(tr -d '[:space:]' < VERSION)"
          git tag "$tag"
          git push origin "$tag"
          if compgen -G "artifacts/*" > /dev/null; then
            gh release create "$tag" --generate-notes artifacts/*
          else
            gh release create "$tag" --generate-notes
          fi
""";

    private static readonly (string File, string Expected)[] Workflows =
    [
        ("ci.yml", CI_WORKFLOW),
        ("nightly.yml", NIGHTLY_WORKFLOW),
        ("release-beta.yml", RELEASE_BETA_WORKFLOW),
        ("release-production.yml", RELEASE_PRODUCTION_WORKFLOW),
    ];

    [Test]
    [MethodDataSource(nameof(WorkflowCases))]
    public async Task EveryWorkflowIsExactlyTheOneTheDesignLockGuards(string file)
    {
        // D5 and D6 are properties of these files: production is promoted only from a beta commit (the gate step of
        // release-production.yml), and nothing reviews a pull request. Pinning each file leaves no step, key, event,
        // permission, secret, action or comment that a guard could miss. The bytes are compared, so a byte order mark or
        // another encoding does not pass; the files hold printable ASCII and line feeds only, so no other line break can
        // hide a line.
        var expected = Workflows.Single(w => w.File == file).Expected;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(Root, ".github", "workflows", file))
            .ConfigureAwait(false);

        await Assert.That(bytes.All(b => b == 0x0A || b is >= 0x20 and <= 0x7E)).IsTrue();
        await Assert.That(bytes.SequenceEqual(Encoding.ASCII.GetBytes(expected + "\n"))).IsTrue();
    }

    private static readonly string[] GithubRoot = ["CODEOWNERS"];

    public static IEnumerable<string> WorkflowCases() => Workflows.Select(w => w.File);

    [Test]
    public async Task TheFilesOfDotGithubAreTheOnesTheDesignLockGuards()
    {
        var github = Path.Combine(Root, ".github");
        var files = Directory
            .GetFiles(github, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(github, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
        var expected = GithubRoot
            .Concat(Workflows.Select(w => "workflows/" + w.File))
            .Order(StringComparer.Ordinal);

        await Assert.That(string.Join(',', files)).IsEqualTo(string.Join(',', expected));
    }

    [Test]
    public async Task ProductionIsPromotedOnlyFromABetaCommit()
    {
        // the pinned file above holds the gate step before the step that tags and releases, in the one job
        var gate = RELEASE_PRODUCTION_WORKFLOW.IndexOf(
            "- name: Require a beta tag on this commit",
            StringComparison.Ordinal
        );

        await Assert.That(gate).IsGreaterThan(0);
        await Assert
            .That(gate)
            .IsLessThan(
                RELEASE_PRODUCTION_WORKFLOW.IndexOf(
                    "- name: Tag and release",
                    StringComparison.Ordinal
                )
            );
        await Assert.That(RELEASE_PRODUCTION_WORKFLOW).Contains("          exit 1\n");
        await Assert.That(RELEASE_PRODUCTION_WORKFLOW).DoesNotContain("continue-on-error");
        await Assert.That(RELEASE_PRODUCTION_WORKFLOW).DoesNotContain("workflow_dispatch");
    }
}
