using System.Text.Json;
using System.Text.Json.Nodes;
using OpenTransport.Validation;

namespace CatalogCheck.Tests;

/// <summary>The file shapes of catalog format 1.1 (OT-CAT-065 to 069).</summary>
internal sealed partial class CatalogCheckTests
{
    private const long ONE_MIB = 1024 * 1024;

    private static JsonObject Files() => JsonNode.Parse(Repository.Catalogs["files.catalog.json"])!.AsObject();

    private static JsonObject HubOperation(JsonObject catalog, string name) =>
        catalog["services"]![0]!["hubs"]![0]!["operations"]!
            .AsArray()
            .Single(o => (string)o!["name"]! == name)!
            .AsObject();

    [Test]
    public async Task AKeyThatAFileShapeForbidsIsReportedAtTheKeyAsNotAllowed()
    {
        var catalog = Files();
        HubOperation(catalog, "Download")["response"] = "string";

        var finding = Checker.Check(catalog.ToJsonString()).Single();

        await Assert
            .That($"{finding.Code}@{finding.Path}")
            .IsEqualTo("schema@/services/0/hubs/0/operations/0/response");
        await Assert.That(finding.Message).IsEqualTo("this key is not allowed here (OT-CAT-001)");
    }

    [Test]
    public async Task AForbiddenKeyIsMatchedByItsWholeSchemaPointer()
    {
        // the forbidden pointer /properties/x is a suffix of the pointer of the allowed, deeper x
        const string SCHEMA = """
            {"type":"object","properties":{"x":false,"outer":{"type":"object","properties":{"x":{"type":"string"}}}}}
            """;
        using var document = JsonDocument.Parse("""{"outer":{"x":1}}""");

        var findings = new CatalogSchema(SCHEMA).Validate(document.RootElement, 8);

        await Assert.That(Joined(findings.Select(f => f.Path))).IsEqualTo("/outer/x");
        await Assert.That(findings.Any(f => f.Message == "this key is not allowed here (OT-CAT-001)")).IsFalse();
    }

    [Test]
    public async Task TheFileShapesBelongToFormat11Only()
    {
        var catalog = Files();
        catalog["format"] = "1.0";

        var findings = Checker.Check(catalog.ToJsonString());

        await Assert.That(findings.All(f => f.Code == "schema")).IsTrue();
        await Assert.That(Pairs(findings)).Contains("schema@/services/0/hubs/0/operations/0/shape");
        await Assert.That(Pairs(findings)).Contains("schema@/services/0/hubs/0/operations/0/file");
    }

    [Test]
    [Arguments(ONE_MIB, ONE_MIB, "")]
    [Arguments(long.MaxValue, long.MaxValue, "")]
    [Arguments(long.MaxValue, long.MaxValue - 1, "file-limit-range@/services/0/hubs/0/operations/3/file/maxTotalBytes")]
    public async Task ByteLimitsAreComparedAsIntegers(long perFile, long total, string expected)
    {
        var catalog = Files();
        var file = HubOperation(catalog, "Upload")["file"]!;
        file["maxFileBytes"] = perFile;
        file["maxTotalBytes"] = total;

        await Assert.That(Pairs(Checker.Check(catalog.ToJsonString()))).IsEqualTo(expected);
    }

    [Test]
    public async Task AFileDefinitionThatIsLeftOpenIsReportedByTheSchemaLint()
    {
        var schema = JsonNode.Parse(Repository.SchemaText)!.AsObject();
        schema["$defs"]!["fileDownload"]!.AsObject().Remove("additionalProperties");

        var problems = CatalogSchema.Lint(schema.ToJsonString());

        await Assert.That(Joined(problems)).Contains("fileDownload");
    }
}
