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
        _ = new CatalogChecker(PaddedTo(SuppliedSchema.MAX_BYTES));

        await Assert
            .That(() => new CatalogChecker(PaddedTo(SuppliedSchema.MAX_BYTES + 1)))
            .Throws<ArgumentException>()
            .WithMessageContaining("the schema text does not compile", StringComparison.Ordinal);
    }

    [Test]
    public async Task TheLimitIsInBytesOfUtf8NotInCharacters()
    {
        // two bytes each: the text is under the limit in UTF-16 code units and over it in bytes
        var padding = new string('é', SuppliedSchema.MAX_BYTES / 2 + 1);
        var text = "{\"description\":\"" + padding + "\"}";

        await Assert.That(text.Length).IsLessThan(SuppliedSchema.MAX_BYTES);
        await Assert
            .That(() => new CatalogChecker(text))
            .Throws<ArgumentException>()
            .WithMessageContaining("bytes and the most is", StringComparison.Ordinal);
    }

    [Test]
    public async Task TheMessageNamesTheSizeAndTheLimit()
    {
        var text = PaddedTo(SuppliedSchema.MAX_BYTES + 7);

        await Assert
            .That(() => new CatalogChecker(text))
            .Throws<ArgumentException>()
            .WithMessageContaining(
                $"{SuppliedSchema.MAX_BYTES + 7} bytes and the most is {SuppliedSchema.MAX_BYTES}",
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
        await Assert.That(catalogSchema * 2).IsLessThan(SuppliedSchema.MAX_BYTES);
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

    // A pattern the engine cannot match in time is the schema's fault: it leaves as the one exception the checker documents, not as the
    // engine's regular-expression exception. A schema text a caller gives may not hold such a pattern (a counted repeat of a group, a
    // look-around), so it is a schema file of the repository that reaches the engine with one.
    [Test]
    public async Task APatternThatTimesOutIsASchemaEvaluationExceptionNotARegexTimeout()
    {
        var schema = CompiledSchema.FromRepositoryText(
            "{\"properties\":{\"x\":{\"pattern\":\"^(a{1,1000}){1,1000}$\"}}}"
        );
        var text = "{\"x\":\"" + new string('a', 5000) + "!\"}";

        await Assert
            .That(() => schema.IsValid(text, 64))
            .Throws<SchemaEvaluationException>()
            .WithMessageContaining("the schema text cannot be evaluated", StringComparison.Ordinal);
    }

    [Test]
    [Arguments(
        "{\"properties\":{\"x\":{\"pattern\":\"^(a{1,1000}){1,1000}$\"}}}",
        "repeats a group a counted number of times"
    )]
    [Arguments("{\"properties\":{\"x\":{\"pattern\":\"^(?=.)(?:.|.){0,40}!$\"}}}", "look-around")]
    [Arguments("{\"properties\":{\"x\":{\"pattern\":\"^(?<!a)b$\"}}}", "look-around")]
    [Arguments("{\"patternProperties\":{\"^(?!a)b$\":{}}}", "look-around")]
    public async Task AnExponentialPatternInASuppliedSchemaIsRefused(string schema, string reason)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining(reason, StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{\"properties\":{\"x\":{\"pattern\":\"^[(?=]a$\"}}}")]
    [Arguments("{\"properties\":{\"x\":{\"pattern\":\"^a\\\\(?=b$\"}}}")]
    [Arguments("{\"properties\":{\"x\":{\"pattern\":\"^(a|b)+$\"}}}")]
    public async Task ABracketOrAnEscapedParenthesisIsNoLookAroundAndAGroupWithoutACountIsNoCountedRepeat(
        string schema
    )
    {
        await Assert.That(() => new CatalogChecker(schema)).ThrowsNothing();
    }

    // a chain of definitions, each an anyOf of one reference to the next
    private static string AnyOfChain(int links)
    {
        var text = new StringBuilder("{\"$ref\":\"#/$defs/d0\",\"$defs\":{");
        for (var i = 0; i < links; i++)
        {
            text.Append(
                CultureInfo.InvariantCulture,
                $"\"d{i}\":{{\"anyOf\":[{{\"$ref\":\"#/$defs/d{i + 1}\"}}]}},"
            );
        }

        return text.Append(CultureInfo.InvariantCulture, $"\"d{links}\":{{}}}}}}").ToString();
    }

    // definitions that each refer twice to the next: a schema of a few hundred bytes that stands for 2^levels subschemas
    private static string FanOut(int levels)
    {
        var text = new StringBuilder("{\"$ref\":\"#/$defs/d0\",\"$defs\":{");
        for (var i = 0; i < levels; i++)
        {
            text.Append(
                CultureInfo.InvariantCulture,
                $"\"d{i}\":{{\"allOf\":[{{\"$ref\":\"#/$defs/d{i + 1}\"}},{{\"$ref\":\"#/$defs/d{i + 1}\"}}]}},"
            );
        }

        return text.Append(CultureInfo.InvariantCulture, $"\"d{levels}\":{{}}}}}}").ToString();
    }

    [Test]
    [Arguments(600)]
    [Arguments(1000)]
    public async Task AChainOfSubschemasOverTheLimitIsAnArgumentExceptionNotAStackOverflow(
        int links
    )
    {
        await Assert
            .That(() => new CatalogChecker(AnyOfChain(links)))
            .Throws<ArgumentException>()
            .WithMessageContaining("nest more than", StringComparison.Ordinal);
    }

    [Test]
    public async Task AChainOfSubschemasWithinTheLimitIsCheckedWithoutAFinding()
    {
        // two levels for each link (the anyOf and the reference): 50 links are 100 of the 128
        var findings = new CatalogChecker(AnyOfChain(50)).Check(RichCatalog);

        await Assert.That(findings.Count).IsEqualTo(0);
    }

    [Test]
    [Arguments(20)]
    [Arguments(28)]
    [Arguments(60)]
    public async Task AFanOutOverTheLimitIsRefusedBeforeTheEngineExpandsIt(int levels)
    {
        // 28 levels are 1.8 KB and took 82 seconds and 26 GB to compile; the refusal reads the text once
        await Assert
            .That(() => new CatalogChecker(FanOut(levels)))
            .Throws<ArgumentException>()
            .WithMessageContaining("expand to more than", StringComparison.Ordinal);
    }

    [Test]
    public async Task AFanOutWithinTheLimitIsCheckedWithoutAFinding()
    {
        var findings = new CatalogChecker(FanOut(8)).Check(RichCatalog);

        await Assert.That(findings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TheSchemaOfTheSpecificationIsAcceptedAndFarFromTheLimits()
    {
        var packed = await File.ReadAllTextAsync(Path.Combine(Root, "spec", "catalog.schema.json"))
            .ConfigureAwait(false);

        var (expanded, chain) = SuppliedSchema.Measure(packed);

        await Assert.That(SuppliedSchema.Refusal(packed, allowLoops: false)).IsNull();
        await Assert.That(expanded * 3).IsLessThan((long)SuppliedSchema.MAX_EXPANSION);
        await Assert.That(chain * 3).IsLessThan(SuppliedSchema.MAX_CHAIN);
    }

    [Test]
    [Arguments("spec/slots.schema.json")]
    [Arguments("vectors/vectors.schema.json")]
    [Arguments("vectors/session.schema.json")]
    [Arguments("vectors/generator-diagnostics.schema.json")]
    [Arguments("conformance/scenarios/scenarios.schema.json")]
    [Arguments("conformance/catalog/refusals.schema.json")]
    public async Task TheSchemaFilesOfTheRepositoryAreAcceptedAsRepositoryFiles(string file)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Root, file)).ConfigureAwait(false);

        await Assert.That(SuppliedSchema.Refusal(text, allowLoops: true)).IsNull();
    }

    [Test]
    public async Task ARecursiveSchemaFileOfTheRepositoryMayLoopAndATextACallerGivesMayNot()
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Root, "vectors", "vectors.schema.json"))
            .ConfigureAwait(false);

        await Assert.That(SuppliedSchema.Refusal(text, allowLoops: true)).IsNull();
        await Assert
            .That(SuppliedSchema.Refusal(text, allowLoops: false))
            .Contains("its references loop");
    }

    // a loop that stays in place is evaluated for ever, whoever gives the schema
    [Test]
    [Arguments("{\"$ref\":\"#\"}")]
    [Arguments("{\"allOf\":[{\"$ref\":\"#\"}]}")]
    [Arguments(
        "{\"$ref\":\"#/$defs/a\",\"$defs\":{\"a\":{\"anyOf\":[{\"not\":{\"$ref\":\"#/$defs/a\"}}]}}}"
    )]
    public async Task ALoopThatStaysInPlaceIsRefusedForARepositoryFileToo(string schema)
    {
        await Assert
            .That(SuppliedSchema.Refusal(schema, allowLoops: true))
            .Contains("without moving into the document");
    }

    [Test]
    public async Task ALoopThroughAKeywordThatMovesIntoTheDocumentIsAllowedForARepositoryFile()
    {
        var tree =
            "{\"$ref\":\"#/$defs/node\",\"$defs\":{\"node\":{\"properties\":{\"children\":{\"items\":{\"$ref\":\"#/$defs/node\"}}}}}}";

        await Assert.That(SuppliedSchema.Refusal(tree, allowLoops: true)).IsNull();
    }

    // A schema that refers back to itself is evaluated once for each level of the document it is given (a document 256 levels
    // deep, 1,024 with the options), and each level may evaluate it more than once: no limit of the text bounds the work or
    // the stack, so such a schema is refused. A tree schema is the plainest case.
    [Test]
    [Arguments(
        "{\"$ref\":\"#/$defs/node\",\"$defs\":{\"node\":{\"properties\":{\"children\":{\"items\":{\"$ref\":\"#/$defs/node\"}}}}}}"
    )]
    // two ways back to the node from one: 2^depth evaluations of a document `{"x":[[[…]]]}` (about 100 bytes of schema)
    [Arguments(
        "{\"properties\":{\"x\":{\"$ref\":\"#/$defs/n\"}},\"$defs\":{\"n\":{\"allOf\":[{\"items\":{\"$ref\":\"#/$defs/n\"}},{\"items\":{\"$ref\":\"#/$defs/n\"}}]}}}"
    )]
    // a loop through two definitions that each step into the document
    [Arguments(
        "{\"$ref\":\"#/$defs/a\",\"$defs\":{\"a\":{\"properties\":{\"p\":{\"$ref\":\"#/$defs/b\"}}},\"b\":{\"items\":{\"$ref\":\"#/$defs/a\"}}}}"
    )]
    public async Task ASchemaThatRefersBackToItselfIsRefused(string schema)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("its references loop", StringComparison.Ordinal);
    }

    // a schema that is only the same definition reached twice is not a loop
    [Test]
    public async Task ADefinitionReachedTwiceIsNotALoop()
    {
        var checker = new CatalogChecker(
            "{\"properties\":{\"a\":{\"$ref\":\"#/$defs/s\"},\"b\":{\"$ref\":\"#/$defs/s\"}},\"$defs\":{\"s\":{\"type\":\"string\"}}}"
        );

        await Assert.That(checker.Check(RichCatalog).Count).IsEqualTo(0);
    }

    // definitions that nothing refers to are compiled by the engine too: a fan-out in them costs as much as one in use
    [Test]
    [Arguments(28)]
    public async Task AFanOutInDefinitionsThatNothingReferencesIsRefused(int levels)
    {
        var withoutRoot = FanOut(levels)
            .Replace("\"$ref\":\"#/$defs/d0\",", string.Empty, StringComparison.Ordinal);

        await Assert
            .That(() => new CatalogChecker(withoutRoot))
            .Throws<ArgumentException>()
            .WithMessageContaining("expand to more than", StringComparison.Ordinal);
    }

    // a $id inside the text changes what the references below it reach, and the analysis follows the root
    [Test]
    public async Task ANestedIdentifierThatRedirectsAReferenceIsRefusedWhereverItIs()
    {
        var schema =
            "{\"$ref\":\"#/$defs/a/properties/b\",\"$defs\":{\"f0\":{},\"a\":{\"$id\":\"https://example.invalid/a\",\"properties\":{\"b\":{\"$ref\":\"#/$defs/f0\"}},\"$defs\":{\"f0\":{\"allOf\":[{\"$ref\":\"#/$defs/f1\"},{\"$ref\":\"#/$defs/f1\"}]},\"f1\":{}}}}}";

        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("'$id'", StringComparison.Ordinal);
    }

    // another dialect has other keywords that hold subschemas (draft 7: dependencies), which the analysis does not follow
    [Test]
    [Arguments(
        "{\"$schema\":\"http://json-schema.org/draft-07/schema#\",\"dependencies\":{\"a\":{}}}"
    )]
    [Arguments("{\"$schema\":\"https://json-schema.org/draft/2019-09/schema\"}")]
    [Arguments(
        "{\"properties\":{\"a\":{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\"}}}"
    )]
    public async Task ASchemaThatNamesAnotherDialectIsRefused(string schema)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("names a dialect", StringComparison.Ordinal);
    }

    [Test]
    public async Task TheDialectOf2020_12NamedAtTheRootIsKept()
    {
        var checker = new CatalogChecker(
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"type\":\"object\"}"
        );

        await Assert.That(checker.Check(RichCatalog).Count).IsEqualTo(0);
    }

    // a match costs the size of the pattern times the size of the text, and a back reference takes time that nothing bounds
    [Test]
    [Arguments("{\"properties\":{\"a\":{\"pattern\":\"(a+)\\\\1\"}}}", "back reference")]
    [Arguments("{\"properties\":{\"a\":{\"pattern\":\"(?<x>a)\\\\k<x>\"}}}", "back reference")]
    [Arguments("{\"patternProperties\":{\"^(a+)\\\\1$\":{}}}", "back reference")]
    public async Task APatternWithABackReferenceIsRefused(string schema, string reason)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining(reason, StringComparison.Ordinal);
    }

    [Test]
    public async Task AnEscapedBackslashFollowedByADigitIsNotABackReference()
    {
        // the pattern \\1 matches a backslash and a 1
        var checker = new CatalogChecker("{\"properties\":{\"a\":{\"pattern\":\"^\\\\\\\\1$\"}}}");

        await Assert.That(checker.Check(RichCatalog).Count).IsEqualTo(0);
    }

    [Test]
    public async Task APatternOverTheLimitIsRefused()
    {
        var schema =
            "{\"properties\":{\"a\":{\"pattern\":\""
            + new string('a', SuppliedSchema.MAX_PATTERN_CHARACTERS + 1)
            + "\"}}}";

        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("characters long and the most is", StringComparison.Ordinal);
    }

    // the results of the engine describe a member name only up to a limit, and the names of the schema are in them
    [Test]
    public async Task AMemberNameOfTheSchemaOverTheLimitOfTheResultsIsRefused()
    {
        var name = new string('a', CompiledSchema.MAX_DESCRIBED_NAME_BYTES + 1);

        await Assert
            .That(() => new CatalogChecker("{\"properties\":{\"" + name + "\":{}}}"))
            .Throws<ArgumentException>()
            .WithMessageContaining("member name of more than", StringComparison.Ordinal);
    }

    [Test]
    public async Task AReferenceToANameOverTheLimitOfTheResultsIsRefused()
    {
        var name = new string('a', CompiledSchema.MAX_DESCRIBED_NAME_BYTES + 1);
        var schema =
            "{\"$ref\":\"#/$defs/"
            + name
            + "\",\"$defs\":{\""
            + name
            + "\":{\"required\":[\"zz\"]}}}";

        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("refers to a pointer over", StringComparison.Ordinal);
    }

    [Test]
    [Arguments("{\"$ref\":\"#/$defs/%61\",\"$defs\":{\"a\":{}}}", "writes as an escape")]
    public async Task AReferenceWithAPercentEscapeIsRefused(string schema, string reason)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining(reason, StringComparison.Ordinal);
    }

    [Test]
    public async Task AnIndexWithALeadingZeroInAReferenceIsNoIndex()
    {
        // RFC 6901: /allOf/01 is no element: the analysis counts the root and the one subschema, and nothing for the reference
        await Assert
            .That(SuppliedSchema.Measure("{\"allOf\":[{}],\"$ref\":\"#/allOf/01\"}").Expanded)
            .IsEqualTo(2);
    }

    // a reference to something that is no subschema of the text: the engine may read a map of subschemas, or the data of an
    // enum, as a schema, and read its members as keywords, which the analysis did not
    [Test]
    [Arguments("{\"$defs\":{\"a\":{}},\"$ref\":\"#/$defs\"}")]
    [Arguments("{\"properties\":{\"a\":{}},\"$ref\":\"#/properties\"}")]
    [Arguments("{\"enum\":[{\"x\":1}],\"$ref\":\"#/enum/0\"}")]
    public async Task AReferenceToWhatIsNoSubschemaIsRefused(string schema)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("not a subschema of the text", StringComparison.Ordinal);
    }

    // a member of a map of subschemas that is a string is no schema: the keyword it is named is read, whatever the context
    [Test]
    public async Task AKeywordNamedInAMapOfSubschemasThatHoldsAStringIsRefused()
    {
        var schema =
            "{\"definitions\":{\"$dynamicRef\":\"#\"},\"items\":{\"allOf\":[{\"$ref\":\"#/definitions\"}]}}";

        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("'$dynamicRef'", StringComparison.Ordinal);
    }

    // `dependencies` holds subschemas in the drafts before 2019-09: it is no keyword of 2020-12 and the analysis does not follow it
    [Test]
    public async Task TheKeywordDependenciesIsRefused()
    {
        await Assert
            .That(() => new CatalogChecker("{\"dependencies\":{\"a\":{}}}"))
            .Throws<ArgumentException>()
            .WithMessageContaining("'dependencies'", StringComparison.Ordinal);
    }

    // the judging builds a pointer for each subschema: names that are long, below the most of a name, make long pointers
    [Test]
    public async Task NamesRepeatedIntoManyLongPointersAreRefused()
    {
        var name = new string('a', 4000);
        var nested = string.Concat(Enumerable.Repeat("{\"properties\":{\"" + name + "\":", 6));
        var entries = string.Join(',', Enumerable.Range(1000, 1500).Select(i => $"\"{i}\":{{}}"));
        var schema = nested + "{\"properties\":{" + entries + "}}" + new string('}', 12);

        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("characters of pointer", StringComparison.Ordinal);
    }

    // the engine parses a reference as a URI and the analysis reads it as written: what a URI writes as an escape is refused
    [Test]
    [Arguments("{\"$ref\":\"#/$defs/a b\",\"$defs\":{\"a b\":{}}}")]
    [Arguments("{\"$ref\":\"#/$defs/a\\\\b\",\"$defs\":{\"a\\\\b\":{}}}")]
    [Arguments("{\"$ref\":\"#/$defs/é\",\"$defs\":{\"é\":{}}}")]
    public async Task AReferenceWithACharacterThatAUriWritesAsAnEscapeIsRefused(string schema)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("write the names plainly", StringComparison.Ordinal);
    }

    [Test]
    public async Task ASchemaThatNamesItselfWithTheIdentifierOfAMetaSchemaIsRefused()
    {
        await Assert
            .That(() =>
                new CatalogChecker("{\"$id\":\"https://json-schema.org/draft/2020-12/schema\"}")
            )
            .Throws<ArgumentException>()
            .WithMessageContaining("identifier of a meta-schema", StringComparison.Ordinal);
    }

    // The results of the engine keep one result for each evaluation: the work is the subschemas of the schema times the values of the document.
    private static string FanOutWithLeaf(int levels, string leaf) =>
        FanOut(levels)
            .Replace($"\"d{levels}\":{{}}", $"\"d{levels}\":{leaf}", StringComparison.Ordinal);

    private static string Zeros(int count) =>
        "{\"format\":\"1.0\",\"x\":[" + string.Join(',', Enumerable.Repeat("0", count)) + "]}";

    [Test]
    public async Task ADocumentThatMakesMoreThanAThousandMillionEvaluationsIsOneFindingAtTheDocument()
    {
        // 10 levels stand for about 12,000 subschemas (each definition counts for the way it is reached and as a definition),
        // and the document has 100,000 values
        var checker = new CatalogChecker(FanOutWithLeaf(10, "{}"));

        var findings = checker.Check(Zeros(100_000));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Path).IsEqualTo(string.Empty);
        await Assert.That(findings[0].Message).Contains("make more than 1000000000 evaluations");
    }

    [Test]
    public async Task ADocumentThatFailsAndMakesMoreEvaluationsThanTheResultsCanDescribeIsOneFindingAtTheDocument()
    {
        // a leaf that refuses: about 12,000 subschemas and 2,500 values are over 20 million evaluations
        var checker = new CatalogChecker(FanOutWithLeaf(10, "false"));

        var findings = checker.Check(Zeros(2_500));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Message).Contains("more than the results can describe");
    }

    [Test]
    public async Task ADocumentThatFailsWithinTheWorkTheResultsCanDescribeIsDescribed()
    {
        var checker = new CatalogChecker(FanOutWithLeaf(10, "false"));

        var findings = checker.Check(Zeros(10));

        await Assert.That(findings.Count).IsGreaterThan(0);
        await Assert.That(findings[0].Message).DoesNotContain("more than the results can describe");
    }

    // an acyclic schema at the limit of the chain is evaluated on a stack of 1 MiB: the engine takes a frame for each level
    [Test]
    public async Task AnAcyclicChainAtTheLimitIsEvaluatedOnAStackOfOneMebibyte()
    {
        // 60 links are 120 of the 128 levels
        var schema = AnyOfChain(60);
        var checker = new CatalogChecker(schema);
        _ = checker.Check(RichCatalog);

        IReadOnlyList<Finding>? findings = null;
        var thread = new System.Threading.Thread(
            () => findings = checker.Check(RichCatalog),
            1024 * 1024
        );
        thread.Start();
        thread.Join();

        await Assert.That(findings!.Count).IsEqualTo(0);
    }

    [Test]
    [Arguments("{\"$ref\":\"https://example.invalid/never.json\"}", "does not stay in the text")]
    [Arguments("{\"$ref\":\"other.json\"}", "does not stay in the text")]
    [Arguments("{\"$ref\":\"#anchor\"}", "does not stay in the text")]
    [Arguments("{\"$dynamicRef\":\"#node\"}", "'$dynamicRef'")]
    [Arguments("{\"properties\":{\"a\":{\"$anchor\":\"x\"}}}", "'$anchor'")]
    [Arguments("{\"properties\":{\"a\":{\"$id\":\"https://example.invalid/a\"}}}", "'$id'")]
    public async Task AReferenceTheAnalysisCannotFollowIsRefused(string schema, string reason)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining(reason, StringComparison.Ordinal);
    }

    [Test]
    public async Task AnIdentifierAtTheRootOfTheSchemaIsKept()
    {
        var checker = new CatalogChecker(
            "{\"$id\":\"https://example.invalid/a\",\"$ref\":\"#/$defs/a\",\"$defs\":{\"a\":{}}}"
        );

        await Assert.That(checker.Check(RichCatalog).Count).IsEqualTo(0);
    }

    // a schema refuses the document through a keyword the leaf filter does not name: the document is refused, once
    [Test]
    [Arguments("false", "")]
    [Arguments("{\"not\":{}}", "")]
    [Arguments("{\"maxProperties\":1}", "")]
    [Arguments("{\"properties\":{\"types\":{\"contains\":{\"type\":\"string\"}}}}", "/types")]
    [Arguments("{\"dependentRequired\":{\"format\":[\"nope\"]}}", "")]
    public async Task ASchemaThatRefusesThroughAnotherKeywordGivesOneSchemaFinding(
        string schema,
        string path
    )
    {
        var findings = new CatalogChecker(schema).Check(RichCatalog);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("schema");
        await Assert.That(findings[0].Path).IsEqualTo(path);
        await Assert.That(findings[0].Message).Contains("the schema refuses this value");
    }

    [Test]
    public async Task AnUnpairedSurrogateEscapeIsRefusedByTheGateNotLabelledAnEngineFault()
    {
        var thrown = await Assert
            .That(() => new CatalogChecker("{\"pattern\":\"\\ud800\"}"))
            .Throws<ArgumentException>();

        await Assert.That(thrown!.Message).Contains("unpaired surrogate escape");
        await Assert.That(thrown.Message).DoesNotContain("the engine refused it");
        await Assert.That(thrown.InnerException).IsNull();
    }

    [Test]
    [Arguments("{\"properties\":{\"\\udc00\":{}}}")]
    [Arguments("{\"enum\":[\"\\ud800\\ud800\"]}")]
    [Arguments("{\"const\":\"\\ud83d\"}")]
    public async Task EveryUnpairedSurrogateEscapeOfASchemaTextIsAnArgumentException(string schema)
    {
        await Assert
            .That(() => new CatalogChecker(schema))
            .Throws<ArgumentException>()
            .WithMessageContaining("the schema text does not compile", StringComparison.Ordinal);
    }
}
