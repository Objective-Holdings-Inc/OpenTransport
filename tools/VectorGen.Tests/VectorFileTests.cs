// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SlotsCheck;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace VectorGen.Tests;

internal sealed class VectorFileTests
{
    private static readonly string Root =
        Generator.FindRoot(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("no spec/slots.json above the test binary");

    private static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));

    private static JsonObject Json(string relative) => JsonNode.Parse(Read(relative))!.AsObject();

    private static readonly Codec DiskCodec = new(
        Fixture.Parse(Read("vectors/fixture.opentransport.json"))
    );

    private static IEnumerable<JsonObject> Cases(string file) =>
        Json("vectors/" + file)["cases"]!.AsArray().Select(c => c!.AsObject());

    [Test]
    public async Task RegeneratingEveryFileGivesTheCommittedBytes()
    {
        var output = Generator.Generate(Root);
        var drift = output
            .Texts.Where(t => !File.Exists(Path.Combine(Root, t.Key)) || Read(t.Key) != t.Value)
            .Select(t => t.Key)
            .ToList();

        await Assert.That(string.Join('\n', output.Findings)).IsEqualTo(string.Empty);
        await Assert.That(string.Join('\n', drift)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("ieee.json")]
    [Arguments("decimal.json")]
    [Arguments("json-numbers.json")]
    [Arguments("objects.json")]
    [Arguments("wire.json")]
    public async Task EveryCaseIsReadAndWrittenAsItStates(string file)
    {
        var problems = new List<string>();
        foreach (var c in Cases(file))
        {
            var id = (string)c["id"]!;
            var type = TypeRef.Parse((string?)c["slot"] ?? (string)c["kind"]!);
            try
            {
                switch ((string)c["expect"]!)
                {
                    case "golden":
                        var value = ValueJson.Canonical(ValueJson.Parse(c["value"]!));
                        Golden(c, type, value, problems, id);
                        break;
                    case "refuse":
                        var bytes =
                            c["inputHex"] is not null ? Hex.Decode((string)c["inputHex"]!)
                            : (string)c["wire"]! == "msgpack" ? Hex.Decode((string)c["input"]!)
                            : Encoding.UTF8.GetBytes((string)c["input"]!);
                        var isMsgPack = (string)c["wire"]! == "msgpack";
                        V ReadIt() =>
                            isMsgPack
                                ? DiskCodec.ReadMsgPack(type, bytes)
                                : DiskCodec.ReadJson(type, bytes);
                        Refuses(id, (string)c["reason"]!, () => ReadIt(), problems);
                        break;
                    case "write-refuse":
                        var written = ValueJson.Parse(c["value"]!);
                        Refuses(
                            id,
                            (string)c["reason"]!,
                            () => DiskCodec.WriteMsgPack(type, written),
                            problems
                        );
                        break;
                    default:
                        var folded = ValueJson.Parse(c["value"]!);
                        var mp = Hex.Encode(DiskCodec.WriteMsgPack(type, folded));
                        if (
                            mp != (string)c["msgpack"]!
                            || DiskCodec.WriteJson(type, folded) != (string)c["json"]!
                        )
                        {
                            problems.Add(id + ": the fold writes other bytes");
                        }

                        if (
                            ValueJson.Canonical(DiskCodec.ReadMsgPack(type, Hex.Decode(mp)))
                            != ValueJson.Canonical(ValueJson.Parse(c["foldedValue"]!))
                        )
                        {
                            problems.Add(id + ": the folded value reads back differently");
                        }

                        break;
                }
            }
            catch (Refusal refusal)
            {
                problems.Add($"{id}: unexpected refusal {refusal.Reason}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEqualTo(string.Empty);
    }

    private static void Golden(
        JsonObject c,
        TypeRef type,
        string canonical,
        List<string> problems,
        string id
    )
    {
        var parsed = ValueJson.Parse(c["value"]!);
        if (c["msgpack"] is { } mp)
        {
            var bytes = DiskCodec.WriteMsgPack(type, parsed);
            if (Hex.Encode(bytes) != (string)mp!)
            {
                problems.Add($"{id}: write gives {Hex.Encode(bytes)}, the file has {(string)mp!}");
            }

            if (
                ValueJson.Canonical(DiskCodec.ReadMsgPack(type, Hex.Decode((string)mp!)))
                != canonical
            )
            {
                problems.Add(id + ": read(msgpack) differs from the value");
            }
        }

        if (c["json"] is { } js)
        {
            var text = DiskCodec.WriteJson(type, parsed);
            if (text != (string)js!)
            {
                problems.Add($"{id}: write gives {text}, the file has {(string)js!}");
            }

            if (
                ValueJson.Canonical(DiskCodec.ReadJson(type, Encoding.UTF8.GetBytes((string)js!)))
                != canonical
            )
            {
                problems.Add(id + ": read(json) differs from the value");
            }
        }
    }

    private static void Refuses(string id, string reason, Action action, List<string> problems)
    {
        try
        {
            action();
            problems.Add($"{id}: accepted, expected {reason}");
        }
        catch (Refusal refusal) when (refusal.Reason == reason) { }
        catch (Refusal refusal)
        {
            problems.Add($"{id}: refused with {refusal.Reason}, expected {reason}");
        }
    }

    [Test]
    public async Task EveryArithmeticCaseGivesItsResult()
    {
        var problems = new List<string>();
        foreach (var c in Cases("decimal-arith.json"))
        {
            var id = (string)c["id"]!;
            var operands = c["operands"]!.AsArray().Select(o => ValueJson.Parse(o!)).ToList();
            try
            {
                var result = ArithCases.Evaluate(
                    (string)c["op"]!,
                    operands,
                    (string?)c["mode"],
                    (string?)c["from"],
                    (string?)c["to"]
                );
                if ((string)c["expect"]! == "write-refuse")
                {
                    problems.Add($"{id}: computed a result, expected {(string)c["reason"]!}");
                }
                else if (
                    ValueJson.Canonical(result)
                    != ValueJson.Canonical(ValueJson.Parse(c["result"]!))
                )
                {
                    problems.Add($"{id}: result differs");
                }
            }
            catch (Refusal refusal)
                when ((string)c["expect"]! == "write-refuse"
                    && refusal.Reason == (string)c["reason"]!
                ) { }
            catch (Refusal refusal)
            {
                problems.Add($"{id}: refused with {refusal.Reason}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AMapWithStringKeysIsNeverSpelledWithItsKey()
    {
        await Assert.That(TypeRef.Parse("map<int32>").Text).IsEqualTo("map<int32>");
        await Assert.That(() => TypeRef.Parse("map<string,int32>")).Throws<FormatException>();
        await Assert.That(TypeRef.Parse("map<uuid,int32>").Text).IsEqualTo("map<uuid,int32>");
    }

    [Test]
    public async Task SlotsCheckPassesOnTheWholeRepository()
    {
        var findings = SlotChecks.Run(SpecSet.Load(Root));

        await Assert.That(string.Join('\n', findings)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheCaseCountsAreThePlannedCounts()
    {
        var problems = new List<string>();
        var manifest = Json("vectors/manifest.json");
        foreach (var file in manifest["files"]!.AsArray().Select(f => f!.AsObject()))
        {
            var name = (string)file["file"]!;
            var cases = Cases(name).ToList();
            foreach (var plan in file["planned"]!.AsArray().Select(p => p!.AsObject()))
            {
                var kind = (string)plan["kind"]!;
                var of = cases.Where(c => (string)c["kind"]! == kind).ToList();
                var actual = (
                    of.Count(c => (string)c["expect"]! == "golden"),
                    of.Count(c => (string)c["expect"]! == "refuse"),
                    of.Count(c => (string)c["expect"]! is "write-refuse" or "write-fold")
                );
                var planned = ((int)plan["golden"]!, (int)plan["refuse"]!, (int)plan["write"]!);
                if (actual != planned)
                {
                    problems.Add($"{name} {kind}: planned {planned}, found {actual}");
                }
            }

            if (
                cases.Count
                != file["planned"]!
                    .AsArray()
                    .Sum(p => (int)p!["golden"]! + (int)p["refuse"]! + (int)p["write"]!)
            )
            {
                problems.Add($"{name}: a case has a kind the manifest does not plan");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task EveryRuleAFileCoversIsCitedByOneOfItsCases()
    {
        var problems = new List<string>();
        foreach (
            var file in Json("vectors/manifest.json")["files"]!.AsArray().Select(f => f!.AsObject())
        )
        {
            var name = (string)file["file"]!;
            var cited = Cases(name)
                .SelectMany(c => c["rules"]!.AsArray().Select(r => (string)r!))
                .ToHashSet(StringComparer.Ordinal);
            problems.AddRange(
                file["covers"]!
                    .AsArray()
                    .Select(r => (string)r!)
                    .Where(r => !cited.Contains(r))
                    .Select(r => $"{name}: no case cites {r}")
            );
            foreach (
                var guard in file["guards"]!
                    .AsArray()
                    .Select(g => (string)g!)
                    .Where(g => g is not ("golden-and-refusal" or "refusal-vectors"))
            )
            {
                if (
                    !Cases(name)
                        .Any(c => c["groups"]?.AsArray().Any(g => (string)g! == guard) == true)
                )
                {
                    problems.Add($"{name}: no case is in the group {guard}");
                }
            }

            var expects = Cases(name)
                .Select(c => (string)c["expect"]!)
                .ToHashSet(StringComparer.Ordinal);
            var planned = file["planned"]!.AsArray().Select(p => p!.AsObject()).ToList();
            if (planned.Any(p => (int)p["golden"]! > 0) && !expects.Contains("golden"))
            {
                problems.Add($"{name}: plans goldens and holds none");
            }

            if (
                planned.Any(p => (int)p["refuse"]! + (int)p["write"]! > 0)
                && !expects.Overlaps(["refuse", "write-refuse", "write-fold"])
            )
            {
                problems.Add($"{name}: plans refusals and holds none");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task NoVectorFileHoldsABannedTerm()
    {
        var pattern = Environment.GetEnvironmentVariable("OT_BANNED_TERMS");
        if (string.IsNullOrWhiteSpace(pattern))
        {
            Skip.Test(
                "OT_BANNED_TERMS is not set; set it to the banned-term regular expression (see CONTRIBUTING.md)"
            );
        }

        var regex = new Regex(pattern!, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var hits = Directory
            .GetFiles(Path.Combine(Root, "vectors"))
            .Concat(
                Directory
                    .GetFiles(
                        Path.Combine(Root, "tools", "VectorGen"),
                        "*",
                        SearchOption.AllDirectories
                    )
                    .Where(f =>
                        !f.Contains(
                            Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
                            StringComparison.Ordinal
                        )
                        && !f.Contains(
                            Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
                            StringComparison.Ordinal
                        )
                    )
            )
            .Where(f => regex.IsMatch(File.ReadAllText(f)))
            .ToList();

        await Assert.That(string.Join('\n', hits)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheFixtureCatalogCarriesThePositionsTheRulesGive()
    {
        var problems = new List<string>();
        var catalog = Fixture.Parse(Read("vectors/fixture.opentransport.json"));
        foreach (
            var node in Json("vectors/fixture.opentransport.json")["types"]!
                .AsArray()
                .Where(t => (string)t!["entry"]! == "object")
        )
        {
            var def = (ObjectDef)catalog.Find((string)node!["name"]!);
            var ranks = catalog.Positions(def);
            foreach (var member in node["members"]!.AsArray())
            {
                if ((int)member!["position"]! != ranks[(string)member["name"]!])
                {
                    problems.Add(
                        $"{def.Name}.{(string)member["name"]!}: position {(int)member["position"]!}, rank {ranks[(string)member["name"]!]}"
                    );
                }
            }
        }

        // the worked examples of OT-WIRE-523
        var leaf = catalog.MemberOrder((ObjectDef)catalog.Find("Leaf"), []).Select(m => m.Name);
        var ordered = catalog
            .MemberOrder((ObjectDef)catalog.Find("Ordered"), [])
            .Select(m => m.Name);
        if (string.Join(' ', leaf) != "id kind createdAt zoom note title")
        {
            problems.Add("Leaf order: " + string.Join(' ', leaf));
        }

        if (string.Join(' ', ordered) != "beta zeta aB alpha mid")
        {
            problems.Add("Ordered order: " + string.Join(' ', ordered));
        }

        await Assert.That(string.Join('\n', problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task EveryGeneratorDiagnosticIsGivenByTheReferenceRules()
    {
        await Assert.That(string.Join('\n', DiagnosticCases.Verify())).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task EverySessionCaseOnDiskIsReadAsItStates()
    {
        var cases = Cases("session.json")
            .Select(c => new SessionCase(
                (string)c["id"]!,
                (string)c["expect"]!,
                [.. c["rules"]!.AsArray().Select(r => (string)r!)],
                (string)c["transport"]!,
                (string?)c["codec"],
                (ulong?)c["stream"],
                (long?)c["limit"],
                c["frame"]?.ToJsonString(),
                (string)c["hex"]!,
                (string?)c["reason"]
            ))
            .ToList();

        await Assert.That(cases.Count).IsGreaterThan(0);
        await Assert.That(string.Join('\n', SessionCases.Verify(cases))).IsEqualTo(string.Empty);
    }
}
