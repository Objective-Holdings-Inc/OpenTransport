using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// A member name longer than the schema engine's results can describe never makes a checker throw: a document that
/// conforms is not affected, and one that does not is one finding at the document that names the length.
/// </summary>
internal sealed class LongMemberNameTests
{
    private const int LIMIT = CompiledSchema.MAX_DESCRIBED_NAME_BYTES;

    private static string Catalog(string name) => "{\"format\":\"1.0\",\"" + name + "\":1}";

    private static string OpenApi(string name) =>
        "{\"openapi\":\"3.2.0\",\"info\":{\"title\":\"t\",\"version\":\"1\"},\"components\":{\"schemas\":{\""
        + name
        + "\":{}}}}";

    [Test]
    public async Task ANameOfTheLimitIsDescribedLikeAnyOther()
    {
        var name = new string('a', LIMIT);

        var findings = new CatalogChecker().Check(Catalog(name));

        // an unknown key: the finding is at the name, as for a short one
        await Assert.That(findings.Any(f => f.Path == "/" + name)).IsTrue();
    }

    [Test]
    public async Task ANameOverTheLimitIsOneFindingAtTheDocumentNotAnException()
    {
        var name = new string('a', LIMIT + 1);

        var findings = new CatalogChecker().Check(Catalog(name));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("schema");
        await Assert.That(findings[0].Path).IsEqualTo(string.Empty);
        await Assert.That(findings[0].Message).Contains($"JSON pointer of {LIMIT + 2} bytes");
    }

    [Test]
    public async Task TheLimitIsInBytesOfUtf8NotInCharacters()
    {
        // a euro sign is three bytes: 1,366 of them are 4,098 bytes in 1,366 characters
        var name = new string('€', LIMIT / 3 + 1);

        var findings = new SpecValidator().Validate(Catalog(name)).Findings;

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert
            .That(findings[0].Message)
            .Contains($"JSON pointer of {Encoding.UTF8.GetByteCount(name) + 1} bytes");
    }

    [Test]
    public async Task TheSpecValidatorGivesTheSameAnswerAsTheCatalogChecker()
    {
        var name = new string('a', 5000);

        var result = new SpecValidator().Validate(Catalog(name));

        await Assert.That(result.Kind).IsEqualTo(DocumentKind.Catalog);
        await Assert.That(result.Findings.Count).IsEqualTo(1);
        await Assert.That(result.Findings[0].Path).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AnOpenApiDocumentThatConformsWithALongNameHasNoFinding()
    {
        // the verdict needs no description of the name, so a long schema name is a document like any other
        var result = new SpecValidator().Validate(OpenApi(new string('a', 5000)));

        await Assert.That(result.Kind).IsEqualTo(DocumentKind.OpenApi32);
        await Assert.That(result.Findings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AnOpenApiDocumentThatFailsTheSchemaWithALongNameIsNotReportedValid()
    {
        // info is missing: the schema refuses the document, and no result can describe the name
        var text =
            "{\"openapi\":\"3.2.0\",\"paths\":{},\"components\":{\"schemas\":{\""
            + new string('a', 5000)
            + "\":{}}}}";

        var result = new SpecValidator().Validate(text);

        await Assert.That(result.Kind).IsEqualTo(DocumentKind.OpenApi32);
        await Assert.That(result.Findings.Count).IsEqualTo(1);
        await Assert.That(result.Findings[0].Code).IsEqualTo("schema");
        await Assert.That(result.Findings[0].Path).IsEqualTo(string.Empty);
        await Assert.That(result.Findings[0].Message).Contains("(OT-OAS-001)");
    }

    // a name is counted as a segment of a pointer, where `~` and `/` take two bytes
    [Test]
    [Arguments('/')]
    [Arguments('~')]
    public async Task ANameOfPointerEscapedBytesOverTheLimitIsOneFindingAtTheDocument(char escaped)
    {
        var name = new string(escaped, LIMIT / 2 + 1);

        var findings = new CatalogChecker().Check(Catalog(name));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Path).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ANameWrittenWithEscapesIsCountedByWhatItStandsFor()
    {
        // 1,000 escapes of one letter: 6,000 bytes of text, 1,000 bytes of name
        var escaped = string.Concat(Enumerable.Repeat("\\u0061", 1000));

        var findings = new CatalogChecker().Check(Catalog(escaped));

        await Assert.That(findings.Any(f => f.Path == "/" + new string('a', 1000))).IsTrue();
    }

    [Test]
    public async Task ANameWithAnUnpairedSurrogateEscapeIsRefusedByTheGateNotMeasured()
    {
        var findings = new CatalogChecker().Check(Catalog("\\udc00"));

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Message).Contains("unpaired surrogate");
    }

    // the engine's results describe a pointer of 4,096 bytes at most, whatever the names on it are: two names of 3,000 bytes are
    // a path of 6,002, and the document is one finding at the document, as one name of 4,096 bytes is
    [Test]
    public async Task TheLimitIsPerPathAndNotPerName()
    {
        var name = new string('a', 3000);
        var text = "{\"format\":\"1.0\",\"" + name + "\":{\"" + name + "\":1}}";

        var findings = new CatalogChecker().Check(text);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Path).IsEqualTo(string.Empty);
        await Assert.That(findings[0].Message).Contains("JSON pointer of 6002 bytes");
    }

    // a name of exactly the limit is described whatever its characters are: the engine writes them as a pointer does
    [Test]
    [Arguments(" ", " ")]
    [Arguments("%", "%")]
    [Arguments("\"", "\\\"")]
    [Arguments("\\", "\\\\")]
    [Arguments("\u0001", "\\u0001")]
    public async Task ANameOfTheLimitIsDescribedWhateverItsCharactersAre(
        string character,
        string written
    )
    {
        var name = string.Concat(Enumerable.Repeat(character, LIMIT));
        var text =
            "{\"format\":\"1.0\",\"" + string.Concat(Enumerable.Repeat(written, LIMIT)) + "\":1}";

        var findings = new CatalogChecker().Check(text);

        await Assert.That(findings.Any(f => f.Path == "/" + name)).IsTrue();
    }

    [Test]
    [Arguments(6_000, "characters of locations")]
    [Arguments(20_000, "pointers of the values of the document")]
    public async Task TheFailuresOfManyValuesUnderLongNamesAreOneRefusalNotAGigabyteOfLocations(
        int leaves,
        string reason
    )
    {
        // 4 levels of names of 1,000 bytes: the pointer of a value at the bottom is 4,004 bytes, within what the results describe, and
        // each of the values there fails the schema and names its pointer: 24 million characters of locations for 6,000 of them (over what
        // is made into text), and 80 million characters of pointers for 20,000 (over what the collector holds)
        const int levels = 4;
        var inner = "{\"type\":\"integer\"}";
        for (var i = 0; i < levels; i++)
        {
            inner = "{\"type\":\"object\",\"additionalProperties\":" + inner + "}";
        }

        var schema = CompiledSchema.FromSuppliedText(
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"additionalProperties\":"
                + inner
                + "}"
        );
        var name = new string('n', 1_000);
        var bottom = string.Join(
            ',',
            Enumerable.Range(0, leaves).Select(i => "\"k" + i + "\":\"x\"")
        );
        var document = new StringBuilder();
        for (var i = 0; i < levels; i++)
        {
            document.Append("{\"").Append(name).Append("\":");
        }

        document.Append('{').Append(bottom).Append('}').Append('}', levels);

        var failures = schema.Failures(document.ToString(), 64);

        await Assert.That(failures.Count).IsEqualTo(1);
        await Assert.That(failures[0].Message).Contains(reason);
    }

    [Test]
    [Arguments(2_094, false)]
    [Arguments(2_095, true)]
    public async Task APathOfSeveralNamesIsDescribedUpToTheBufferOfTheResultsAndRefusedBeyondIt(
        int secondName,
        bool refused
    )
    {
        var schema = CompiledSchema.FromSuppliedText(
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"type\":\"object\",\"additionalProperties\":{\"type\":\"object\",\"additionalProperties\":{\"type\":\"integer\"}}}"
        );
        var document =
            "{\"" + new string('a', 2_000) + "\":{\"" + new string('b', secondName) + "\":\"x\"}}";

        var failures = schema.Failures(document, 64);

        // the value "x" is at /aaaa.../bbbb...: 1 + 2,000 + 1 + secondName bytes, which is 4,096 at 2,094
        await Assert.That(failures.Count > 0).IsTrue();
        await Assert
            .That(
                failures.Any(f =>
                    f.Message.Contains(
                        "results of the schema can describe at most",
                        StringComparison.Ordinal
                    )
                )
            )
            .IsEqualTo(refused);
    }

    [Test]
    public async Task APathOfArrayIndexesAndNamesIsCountedLikeAPathOfNames()
    {
        // an array of 11 items puts "/10" (3 bytes) in the pointer of its last item: the count of a long path takes the digits
        var schema = CompiledSchema.FromSuppliedText(
            "{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",\"type\":\"object\",\"additionalProperties\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"}}}"
        );
        var items = string.Join(',', Enumerable.Repeat("\"x\"", 11));
        // "/" + name + "/10" = 4,096 bytes with a name of 4,092
        var within = "{\"" + new string('a', 4_092) + "\":[" + items + "]}";
        var over = "{\"" + new string('a', 4_093) + "\":[" + items + "]}";

        var describedWithin = schema.Failures(within, 64);
        var describedOver = schema.Failures(over, 64);

        await Assert
            .That(describedWithin.Any(f => f.Message.Contains("at most", StringComparison.Ordinal)))
            .IsFalse();
        await Assert.That(describedOver.Count).IsEqualTo(1);
        await Assert.That(describedOver[0].Message).Contains("JSON pointer of 4097 bytes");
    }

    // The collector writes the place of each keyword in the schema too, in a buffer that a path of 4,080 bytes overflowed and one of
    // 4,149 did not (measured on 5.8.14): the schema text passes every limit of its judging, the document has a pointer of 8 bytes,
    // and the failure is one refusal of the document, never an exception
    [Test]
    public async Task ASchemaWhosePathsAreLongerThanTheBufferOfTheResultsGivesOneFindingNotAnException()
    {
        var key = string.Join("|", Enumerable.Repeat("a", 500));
        var inner = "{\"type\":\"integer\"}";
        for (var i = 0; i < 4; i++)
        {
            inner = "{\"patternProperties\":{\"" + key + "\":" + inner + "}}";
        }

        var schema = CompiledSchema.FromSuppliedText(
            inner.Insert(1, "\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",")
        );

        var failures = schema.Failures("{\"a\":{\"a\":{\"a\":{\"a\":\"x\"}}}}", 64);

        await Assert.That(failures.Count).IsEqualTo(1);
        await Assert.That(failures[0].Message).Contains("cannot describe the failures");
    }
}
