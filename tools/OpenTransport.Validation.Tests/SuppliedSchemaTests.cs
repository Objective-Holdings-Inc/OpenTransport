// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// A schema text a caller gives <see cref="CatalogChecker"/> is bounded in size and depth before the engine reads
/// it, and cannot take the rules past what the packed schema guarantees.
/// </summary>
internal sealed class SuppliedSchemaTests
{
    private static readonly string Root = FindRoot();

    private static readonly string RichCatalog = File.ReadAllText(
        Path.Combine(Root, "conformance", "catalog", "rich.catalog.json")
    );

    // the reader of the engine's compiler reads 64 levels and no more
    private const int ENGINE_SCHEMA_DEPTH = 64;

    private static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "spec", "catalog.md")))
            {
                return d.FullName;
            }
        }

        throw new InvalidOperationException("no spec/catalog.md above the test binary");
    }

    // a schema of exactly `bytes` UTF-8 bytes that accepts everything: the text is judged by its size
    private static string PaddedTo(int bytes) => "{}" + new string(' ', bytes - 2);

    [Test]
    public async Task ASchemaTextOfTheLimitCompilesAndOneByteMoreIsAnArgumentException()
    {
        _ = new CatalogChecker(PaddedTo(CatalogSchema.MAX_SCHEMA_BYTES));

        await Assert
            .That(() => new CatalogChecker(PaddedTo(CatalogSchema.MAX_SCHEMA_BYTES + 1)))
            .Throws<ArgumentException>()
            .WithMessageContaining("the schema text does not compile", StringComparison.Ordinal);
    }

    [Test]
    public async Task TheLimitIsInBytesOfUtf8NotInCharacters()
    {
        // two bytes each: the text is under the limit in UTF-16 code units and over it in bytes
        var padding = new string('é', CatalogSchema.MAX_SCHEMA_BYTES / 2 + 1);
        var text = "{\"description\":\"" + padding + "\"}";

        await Assert.That(text.Length).IsLessThan(CatalogSchema.MAX_SCHEMA_BYTES);
        await Assert
            .That(() => new CatalogChecker(text))
            .Throws<ArgumentException>()
            .WithMessageContaining("bytes and the most is", StringComparison.Ordinal);
    }

    [Test]
    public async Task TheMessageNamesTheSizeAndTheLimit()
    {
        var text = PaddedTo(CatalogSchema.MAX_SCHEMA_BYTES + 7);

        await Assert
            .That(() => new CatalogChecker(text))
            .Throws<ArgumentException>()
            .WithMessageContaining(
                $"{CatalogSchema.MAX_SCHEMA_BYTES + 7} bytes and the most is {CatalogSchema.MAX_SCHEMA_BYTES}",
                StringComparison.Ordinal
            );
    }

    [Test]
    public async Task TheLimitLeavesRoomForTheCatalogSchemaOfTheSpecification()
    {
        var catalogSchema = Encoding.UTF8.GetByteCount(
            await File.ReadAllTextAsync(Path.Combine(Root, "spec", "catalog.schema.json"))
                .ConfigureAwait(false)
        );

        // the schema of the specification is a fraction of the size limit: the limit leaves it headroom, it is not a fit
        await Assert.That(catalogSchema * 2).IsLessThan(CatalogSchema.MAX_SCHEMA_BYTES);
    }

    [Test]
    [Arguments(ENGINE_SCHEMA_DEPTH, true)]
    [Arguments(ENGINE_SCHEMA_DEPTH + 1, false)]
    [Arguments(1000, false)]
    public async Task ASchemaNestedPastTheDepthOfTheReaderIsAnArgumentException(
        int depth,
        bool compiles
    )
    {
        // exactly `depth` levels: one object per level, the `{}` at the bottom is the last
        var text =
            string.Concat(Enumerable.Repeat("{\"not\":", depth - 1))
            + "{}"
            + new string('}', depth - 1);

        if (compiles)
        {
            _ = new CatalogChecker(text);
            return;
        }

        await Assert
            .That(() => new CatalogChecker(text))
            .Throws<ArgumentException>()
            .WithMessageContaining("the schema text does not compile", StringComparison.Ordinal);
    }

    public static IEnumerable<string> PermissiveSchemas() =>
        ["true", "{}", "{\"type\":\"object\"}", "{\"$defs\":{}}"];

    /// <summary>Documents the rules cannot read: what the packed schema refuses but a permissive one lets through.</summary>
    public static IEnumerable<string> UnreadableDocuments()
    {
        yield return "{}";
        yield return "[]";
        yield return "null";
        yield return "7";
        yield return "\"text\"";
        yield return "{\"format\":\"1.0\"}";
        yield return "{\"format\":1}";
        yield return "{\"format\":\"1.0\",\"types\":7}";

        // one node of each role in a catalog (the first of the members of the types, the first of the operations, and
        // so on), taken out and put back as each kind of wrong value: the rules read each role at one place
        var roles = new HashSet<string>(StringComparer.Ordinal);
        foreach (
            var path in Walk(JsonNode.Parse(RichCatalog), string.Empty)
                .Where(p => p.Length > 0 && roles.Add(RoleOf(p)))
        )
        {
            yield return Mutate(path, null);
            foreach (var replacement in new[] { "null", "7", "\"x\"", "[]", "{}" })
            {
                yield return Mutate(path, replacement);
            }
        }
    }

    // the path with each array index replaced by a star
    private static string RoleOf(string path) =>
        string.Join(
            '/',
            path.Split('/').Select(s => s.Length > 0 && s.All(char.IsAsciiDigit) ? "*" : s)
        );

    private static IEnumerable<string> Walk(JsonNode? node, string path)
    {
        yield return path;
        switch (node)
        {
            case JsonObject o:
                foreach (var (key, value) in o)
                {
                    foreach (
                        var p in Walk(
                            value,
                            path + "/" + key.Replace("/", "~1", StringComparison.Ordinal)
                        )
                    )
                    {
                        yield return p;
                    }
                }

                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    foreach (var p in Walk(a[i], path + "/" + i))
                    {
                        yield return p;
                    }
                }

                break;
            default:
                break;
        }
    }

    // the catalog with the node at `path` taken out (`replacement` null) or replaced by the JSON text
    private static string Mutate(string path, string? replacement)
    {
        var root = JsonNode.Parse(RichCatalog)!;
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Replace("~1", "/", StringComparison.Ordinal))
            .ToArray();
        var parent = root;
        foreach (var part in parts[..^1])
        {
            parent = parent is JsonObject o
                ? o[part]!
                : parent.AsArray()[int.Parse(part, CultureInfo.InvariantCulture)]!;
        }

        var value = replacement is null ? null : JsonNode.Parse(replacement);
        var key = parts[^1];
        if (parent is JsonObject owner)
        {
            if (replacement is null)
            {
                owner.Remove(key);
            }
            else
            {
                owner[key] = value;
            }
        }
        else
        {
            var array = parent.AsArray();
            var index = int.Parse(key, CultureInfo.InvariantCulture);
            if (replacement is null)
            {
                array.RemoveAt(index);
            }
            else
            {
                array[index] = value;
            }
        }

        return root.ToJsonString();
    }

    [Test]
    [MethodDataSource(nameof(PermissiveSchemas))]
    public async Task APermissiveSchemaGivesTheFindingsOfThePackedSchemaForEveryDocument(
        string schema
    )
    {
        var packed = new CatalogChecker();
        var permissive = new CatalogChecker(schema);
        var failures = new List<string>();
        var count = 0;
        foreach (var document in UnreadableDocuments())
        {
            count++;
            try
            {
                var expected = string.Join("\n", packed.Check(document));
                var actual = string.Join("\n", permissive.Check(document));
                if (expected != actual)
                {
                    failures.Add(
                        $"{document[..Math.Min(80, document.Length)]}: '{actual}' instead of '{expected}'"
                    );
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failures.Add(
                    $"{document[..Math.Min(80, document.Length)]}: {e.GetType().Name} at {e.StackTrace?.Split('\n')[0].Trim()}"
                );
            }
        }

        await Assert.That(count).IsGreaterThan(300);
        await Assert.That(string.Join("\n", failures.Take(10))).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ASchemaThatRefusesADocumentReportsOnlyItsOwnFindings()
    {
        // the supplied schema forbids every key: the findings are its own, the packed schema adds none
        var checker = new CatalogChecker("{\"type\":\"object\",\"additionalProperties\":false}");

        var findings = checker.Check(RichCatalog);

        await Assert.That(findings.Count).IsGreaterThan(0);
        await Assert.That(findings.All(f => f.Code == "schema")).IsTrue();
        await Assert.That(findings.Any(f => f.Path == "/format")).IsTrue();
    }

    // A pattern the engine cannot match in time is the schema's fault: it leaves Check as the one exception the
    // checker documents, not as the engine's regular-expression exception.
    [Test]
    public async Task APatternThatTimesOutIsASchemaEvaluationExceptionNotARegexTimeout()
    {
        var checker = new CatalogChecker(
            "{\"properties\":{\"x\":{\"pattern\":\"^(a{1,1000}){1,1000}$\"}}}"
        );
        var text = "{\"x\":\"" + new string('a', 5000) + "!\"}";

        await Assert
            .That(() => checker.Check(text))
            .Throws<InvalidOperationException>()
            .WithMessageContaining("the schema text cannot be evaluated", StringComparison.Ordinal);
    }
}
