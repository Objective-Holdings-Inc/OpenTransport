using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The upgrade check of the JSON Schema engine: the answers of JSON Schema 2020-12 the validator relies on
/// (SchemaEngine/probes.json), the codes and pointers of the catalog checker over a fixed corpus of mutated
/// catalogs (SchemaEngine/catalog-findings.txt), and the isolation of two compiled schemas. A new engine
/// version passes all three, or the changed answers are reviewed and the files are updated in the same change
/// (a failure lists the documents whose findings changed).
/// </summary>
internal sealed class SchemaEngineTests
{
    private const ulong CORPUS_SEED = 0x4A534F4E53434845UL;
    private const int CORPUS_DOCUMENTS = 300;
    private const int LINE_FEED_STRIDE = 5;
    private const int ISOLATION_RUNS = 200;
    private const ulong SCHEMA_FUZZ_SEED = 0x5EED20261207AAAAUL;
    private const int SCHEMA_FUZZ_TEXTS = 600;

    // Schemas large enough for the mutator to edit a few times.
    private static readonly string[] SchemaFuzzSeeds =
    [
        "spec/catalog.schema.json",
        "spec/slots.schema.json",
        "vectors/vectors.schema.json",
        "conformance/scenarios/scenarios.schema.json",
    ];

    // The fixtures of the corpus, named so that a new fixture does not change the snapshot by itself.
    private static readonly string[] CorpusFixtures =
    [
        "client-defaults.catalog.json",
        "duplex-hub.catalog.json",
        "minimal.catalog.json",
        "objects.catalog.json",
        "rich.catalog.json",
    ];

    private static string Root()
    {
        for (
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            dir is not null;
            dir = dir.Parent
        )
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "catalog.md")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("the repository root was not found");
    }

    private static string Folder() =>
        Path.Combine(Root(), "tools", "OpenTransport.Validation.Tests", "SchemaEngine");

    [Test]
    public async Task EveryProbeHasTheAnswerOfTheSpecification()
    {
        using var probes = JsonDocument.Parse(
            await File.ReadAllTextAsync(Path.Combine(Folder(), "probes.json")).ConfigureAwait(false)
        );
        var wrong = new List<string>();
        foreach (var probe in probes.RootElement.GetProperty("cases"u8).EnumerateArray())
        {
            var id = probe.GetProperty("id"u8).GetString()!;
            var schema = probe.GetProperty("schema"u8).GetRawText();
            var instance = probe.GetProperty("instance"u8).GetString()!;
            if (probe.TryGetProperty("refusedAtCompile"u8, out _))
            {
                if (Compiles(schema))
                {
                    wrong.Add($"{id}: compiled, the specification refuses it");
                }

                continue;
            }

            var expected = probe.GetProperty("valid"u8).GetBoolean();
            if (
                CompiledSchema.FromText(schema).IsValid(instance, DocumentGate.DEFAULT_MAX_DEPTH)
                != expected
            )
            {
                wrong.Add($"{id}: the engine says {!expected}, the specification says {expected}");
            }
        }

        await Assert.That(string.Join("\n", wrong)).IsEqualTo(string.Empty);
    }

    // A schema with a reference to a document nobody gives is refused when it is compiled.
    private static bool Compiles(string schema)
    {
        try
        {
            _ = CompiledSchema.FromText(schema);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    [Test]
    [Arguments("{not json")]
    [Arguments("")]
    [Arguments("{\"$ref\":\"https://example.invalid/never.json\"}")]
    [Arguments("{\"pattern\":\"(\"}")]
    [Arguments("{\"pattern\":\"\\udc00\"}")]
    [Arguments("{\"properties\":{\"\\ud800\":{}}}")]
    [Arguments("{\"enum\":[\"\\ud800\"]}")]
    public async Task ASchemaTextThatDoesNotCompileIsAnArgumentException(string schemaText)
    {
        await Assert
            .That(() => new CatalogChecker(schemaText))
            .Throws<ArgumentException>()
            .WithMessageContaining("the schema text does not compile", StringComparison.Ordinal);
    }

    // The engine compiles a schema whose references loop without consuming the document and refuses it only when
    // it evaluates one: Check throws an InvalidOperationException that names the schema, never the engine's type.
    [Test]
    [Arguments("{\"$ref\":\"#\"}")]
    [Arguments("{\"allOf\":[{\"$ref\":\"#\"}]}")]
    [Arguments("{\"$defs\":{\"a\":{\"$ref\":\"#/$defs/a\"}},\"$ref\":\"#/$defs/a\"}")]
    public async Task ASchemaThatRecursesInPlaceMakesCheckThrowAnInvalidOperationException(
        string schemaText
    )
    {
        var checker = new CatalogChecker(schemaText);

        await Assert
            .That(() => checker.Check("{}"u8))
            .Throws<InvalidOperationException>()
            .WithMessageContaining("the schema text cannot be evaluated", StringComparison.Ordinal);
    }

    [Test]
    public async Task EveryMutatedSchemaTextEitherCompilesOrIsAnArgumentException()
    {
        var root = Root();
        var seeds = SchemaFuzzSeeds
            .Select(name => File.ReadAllText(Path.Combine(root, name)))
            .ToArray();
        var random = new SeededSource(SCHEMA_FUZZ_SEED);
        var compiled = 0;
        var refused = 0;
        for (var i = 0; i < SCHEMA_FUZZ_TEXTS; i++)
        {
            var text = DocumentMutator.Mutate(seeds[i % seeds.Length], random).Text;
            try
            {
                _ = new CatalogChecker(text);
                compiled++;
            }
            catch (ArgumentException)
            {
                // the documented refusal; any other exception fails the test with its own type and text
                refused++;
            }
        }

        await Assert.That(compiled).IsGreaterThan(0);
        await Assert.That(refused).IsGreaterThan(0);
    }

    [Test]
    [Arguments("email", "\"not an email\"")]
    [Arguments("uri-reference", "\"\\\\\\\\ not a uri\"")]
    [Arguments("date-time", "\"yesterday\"")]
    [Arguments("media-range", "\"not a media range\"")]
    public async Task AFormatKeywordIsAnAnnotationOnly(string format, string instance)
    {
        var schema = CompiledSchema.FromText(
            $$"""{"$schema":"https://json-schema.org/draft/2020-12/schema","type":"string","format":"{{format}}"}"""
        );
        await Assert.That(schema.IsValid(instance, DocumentGate.DEFAULT_MAX_DEPTH)).IsTrue();
        await Assert.That(schema.IsValid("5", DocumentGate.DEFAULT_MAX_DEPTH)).IsFalse();
    }

    [Test]
    public async Task TwoCheckersOverSchemasWithOneIdKeepTheirOwnRulesWhenBuiltAtOnce()
    {
        var root = Root();
        var schema = await File.ReadAllTextAsync(Path.Combine(root, "spec", "catalog.schema.json"))
            .ConfigureAwait(false);
        const string TYPE_NAME = "\"pattern\": \"^[A-Z][A-Za-z0-9]*$\"";
        await Assert.That(schema.Contains(TYPE_NAME, StringComparison.Ordinal)).IsTrue();
        // the same $id, and type names that must start with a lowercase letter
        var lowercase = schema.Replace(
            TYPE_NAME,
            "\"pattern\": \"^[a-z][A-Za-z0-9]*$\"",
            StringComparison.Ordinal
        );
        var catalog = await File.ReadAllTextAsync(
                Path.Combine(root, "conformance", "catalog", "rich.catalog.json")
            )
            .ConfigureAwait(false);
        var wrong = 0;
        await Parallel
            .ForEachAsync(
                Enumerable.Range(0, ISOLATION_RUNS),
                new ParallelOptions { MaxDegreeOfParallelism = 16 },
                (i, _) =>
                {
                    var own = i % 2 == 0;
                    var findings = new CatalogChecker(own ? schema : lowercase).Check(catalog);
                    var refused = findings.Any(f => f.Code == "invalid-type-name");
                    if (refused == own)
                    {
                        Interlocked.Increment(ref wrong);
                    }

                    return ValueTask.CompletedTask;
                }
            )
            .ConfigureAwait(false);
        await Assert.That(wrong).IsEqualTo(0);
    }

    [Test]
    public async Task TheCatalogFindingsOverTheCorpusAreTheRecordedOnes()
    {
        var folder = Folder();
        var actual = CatalogFindings(Path.Combine(Root(), "conformance", "catalog"));
        var expected = await File.ReadAllTextAsync(Path.Combine(folder, "catalog-findings.txt"))
            .ConfigureAwait(false);
        // OT_RECORD_CATALOG_FINDINGS=1 records the new list after a reviewed change of the engine or of a fixture, and nothing else writes it.
        if (Environment.GetEnvironmentVariable("OT_RECORD_CATALOG_FINDINGS") == "1")
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "catalog-findings.txt"), actual)
                .ConfigureAwait(false);
            return;
        }

        await Assert.That(Differences(expected, actual)).IsEqualTo(string.Empty);
    }

    // The documents whose findings differ, each with the recorded and the new findings, at most 20 of them.
    private static string Differences(string expected, string actual)
    {
        var before = Blocks(expected);
        var after = Blocks(actual);
        var text = new StringBuilder();
        var shown = 0;
        foreach (var label in before.Keys.Union(after.Keys))
        {
            var was = before.GetValueOrDefault(label, "(absent)\n");
            var now = after.GetValueOrDefault(label, "(absent)\n");
            if (was != now && shown++ < 20)
            {
                text.Append(label)
                    .Append("\n recorded:\n")
                    .Append(was)
                    .Append(" now:\n")
                    .Append(now);
            }
        }

        return shown > 20
            ? text.Append(CultureInfo.InvariantCulture, $"... {shown - 20} more\n").ToString()
            : text.ToString();
    }

    private static Dictionary<string, string> Blocks(string findings)
    {
        var blocks = new Dictionary<string, string>(StringComparer.Ordinal);
        string? label = null;
        foreach (var line in findings.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith("  ", StringComparison.Ordinal))
            {
                label = line;
                blocks[label] = string.Empty;
            }
            else if (label is not null)
            {
                blocks[label] += line + "\n";
            }
        }

        return blocks;
    }

    private static ulong NameHash(string name)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in name)
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        return hash;
    }

    // One line per document: its label, then the code and the pointer of each finding. The library's own
    // message is left out: its wording is not part of the contract, the codes and pointers are.
    private static string CatalogFindings(string fixtures)
    {
        var checker = new CatalogChecker();
        var documents = new List<(string Label, string Text)>();
        var seeds = CorpusFixtures
            .Select(name => (name, File.ReadAllText(Path.Combine(fixtures, name))))
            .ToArray();
        // one stream of mutations per fixture, seeded by its name: a change of one fixture changes the mutations of
        // that fixture only, so the recorded list stays reviewable
        foreach (var (name, seed) in seeds)
        {
            var random = new SeededSource(CORPUS_SEED ^ NameHash(name));
            for (var i = 0; i < CORPUS_DOCUMENTS / seeds.Length; i++)
            {
                documents.Add(($"{name} mutation {i}", DocumentMutator.Mutate(seed, random).Text));
            }
        }

        foreach (var (name, seed) in seeds)
        {
            documents.AddRange(LineFeedVariants(name, seed));
        }

        var text = new StringBuilder();
        foreach (var (label, document) in documents)
        {
            text.Append(label).Append('\n');
            foreach (var finding in checker.Check(document))
            {
                text.Append("  ")
                    .Append(finding.Code)
                    .Append(' ')
                    .Append(finding.Path)
                    .Append('\n');
            }
        }

        return text.ToString();
    }

    // Every fifth string of the fixture with a line feed at its end, one per document.
    private static IEnumerable<(string Label, string Text)> LineFeedVariants(
        string name,
        string seed
    )
    {
        var count = Strings(JsonNode.Parse(seed)!).Count();
        for (var k = 0; k < count; k += LINE_FEED_STRIDE)
        {
            var root = JsonNode.Parse(seed)!;
            var target = Strings(root).ElementAt(k);
            var pointer = target.GetPath();
            target.ReplaceWith(JsonValue.Create(target.GetValue<string>() + "\n"));
            yield return ($"{name} line feed at {pointer}", root.ToJsonString());
        }
    }

    private static IEnumerable<JsonValue> Strings(JsonNode node) =>
        node switch
        {
            JsonObject obj => obj.SelectMany(p => p.Value is null ? [] : Strings(p.Value)),
            JsonArray array => array.SelectMany(v => v is null ? [] : Strings(v)),
            JsonValue value when value.GetValueKind() == JsonValueKind.String => [value],
            _ => [],
        };
}
