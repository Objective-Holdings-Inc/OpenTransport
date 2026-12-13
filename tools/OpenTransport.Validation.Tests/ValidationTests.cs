using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OpenTransport.Validation.Testing;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

internal sealed class ValidationTests
{
    private static readonly string Root =
        CatalogRoot()
        ?? throw new InvalidOperationException("no spec/catalog.md above the test binary");

    private static readonly string Rich = File.ReadAllText(
        Path.Combine(Root, "conformance", "catalog", "rich.catalog.json")
    );

    private static readonly string CatalogSchemaText = File.ReadAllText(
        Path.Combine(Root, "spec", "catalog.schema.json")
    );

    [Test]
    public async Task TheJoinerDataIsPackedInTheAssemblyAndJudgesTheJoinersCatalog()
    {
        var names = typeof(CatalogChecker).Assembly.GetManifestResourceNames();
        var joiners = await File.ReadAllTextAsync(
                Path.Combine(Root, "conformance", "catalog", "joiners.catalog.json")
            )
            .ConfigureAwait(false);

        var findings = new CatalogChecker().Check(joiners);

        await Assert.That(names).Contains(JoinerContexts.RESOURCE_NAME);
        await Assert.That(findings.Count).IsEqualTo(0);
    }

    private const string MINIMAL_OPEN_API = """
        {
          "openapi": "3.2.0",
          "info": { "title": "Ping", "version": "1.0.0" },
          "paths": {
            "/ping": {
              "get": {
                "operationId": "ping",
                "responses": { "200": { "description": "ok" } }
              }
            }
          }
        }
        """;

    private static string? CatalogRoot()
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

        return null;
    }

    [Test]
    public async Task ThePackedSchemaMatchesTheSpecFile()
    {
        await Assert.That(EmbeddedSchemas.Catalog).IsEqualTo(CatalogSchemaText);
    }

    [Test]
    public async Task SpecValidatorAcceptsTheRichCatalogAndDetectsItsKind()
    {
        var result = new SpecValidator(
            new ValidationOptions { IncludeLineColumn = false }
        ).Validate(Rich);

        await Assert.That(result.Kind).IsEqualTo(DocumentKind.Catalog);
        await Assert.That(result.IsValid).IsTrue();
        await Assert.That(result.Findings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task SpecValidatorAcceptsBytesAndAStreamOfTheRichCatalog()
    {
        var utf8 = Encoding.UTF8.GetBytes(Rich);
        var fromBytes = new SpecValidator(
            new ValidationOptions { IncludeLineColumn = false }
        ).Validate(utf8.AsSpan());
        using var stream = new MemoryStream(utf8);
        var fromStream = new SpecValidator(
            new ValidationOptions { IncludeLineColumn = false }
        ).Validate(stream);

        await Assert.That(fromBytes.IsValid).IsTrue();
        await Assert.That(fromStream.IsValid).IsTrue();
    }

    [Test]
    public async Task SpecValidatorRefusesABrokenCatalogWithAPointerAndARuleId()
    {
        var broken = """
            {
              "format": "1.0",
              "info": { "title": "x", "version": "1.0" },
              "types": [{
                "name": "Note",
                "entry": "object",
                "members": [{ "name": "id", "type": "int32", "position": 0, "order": -1 }]
              }],
              "services": []
            }
            """;
        var result = new SpecValidator().Validate(broken);
        var finding = result.Findings.First(f => f.Code == "negative-order");

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(finding.Path).Contains("/types/");
        await Assert.That(finding.RuleId).IsEqualTo("OT-WIRE-523");
        await Assert.That(finding.Line is > 0).IsTrue();
        await Assert.That(finding.Column is > 0).IsTrue();
    }

    [Test]
    public async Task SpecValidatorDetectsOpenApi32()
    {
        await Assert.That(SpecValidator.Detect(MINIMAL_OPEN_API)).IsEqualTo(DocumentKind.OpenApi32);
        var result = new SpecValidator(
            new ValidationOptions { IncludeLineColumn = false }
        ).Validate(MINIMAL_OPEN_API);
        await Assert.That(result.Kind).IsEqualTo(DocumentKind.OpenApi32);
        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task OpenApiValidatorRefusesADuplicateOperationId()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "Ping", "version": "1.0.0" },
              "paths": {
                "/a": { "get": { "operationId": "dup", "responses": { "200": { "description": "ok" } } } },
                "/b": { "get": { "operationId": "dup", "responses": { "200": { "description": "ok" } } } }
              }
            }
            """;
        var findings = new OpenApiValidator().Check(json);
        await Assert.That(findings.Any(f => f.Code == "duplicate-operation-id")).IsTrue();
        await Assert
            .That(findings.First(f => f.Code == "duplicate-operation-id").RuleId)
            .IsEqualTo("OT-OAS-002");
    }

    [Test]
    public async Task OpenApiValidatorRefusesAnUnresolvedRef()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "Ping", "version": "1.0.0" },
              "paths": {
                "/ping": {
                  "get": {
                    "responses": {
                      "200": { "$ref": "#/components/responses/Missing" }
                    }
                  }
                }
              }
            }
            """;
        var findings = new OpenApiValidator().Check(json);
        await Assert.That(findings.Any(f => f.Code == "unresolved-ref")).IsTrue();
    }

    [Test]
    public async Task OpenApiValidatorRefusesAnUndeclaredPathParameter()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "Ping", "version": "1.0.0" },
              "paths": {
                "/items/{id}": {
                  "get": {
                    "responses": { "200": { "description": "ok" } }
                  }
                }
              }
            }
            """;
        var findings = new OpenApiValidator().Check(json);
        await Assert.That(findings.Any(f => f.Code == "undeclared-path-parameter")).IsTrue();
    }

    [Test]
    public async Task MergedOpenApiRefusesDuplicateDtoShapesAndADanglingSection()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "Merged", "version": "1.0.0" },
              "paths": {
                "/left": { "summary": "empty section" }
              },
              "components": {
                "schemas": {
                  "Note": { "type": "object", "properties": { "id": { "type": "string" } } },
                  "Note2": { "title": "Note", "type": "object", "properties": { "id": { "type": "integer" } } }
                }
              }
            }
            """;
        var findings = MergedDocumentRules.CheckMergedOpenApi(json);
        await Assert.That(findings.Any(f => f.Code == "duplicate-dto-shape")).IsTrue();
        await Assert.That(findings.Any(f => f.Code == "dangling-sub-path")).IsTrue();
    }

    [Test]
    public async Task CatalogMergeRefusesATypeThatDiffersAcrossFragments()
    {
        var left =
            """{"format":"1.0","info":{"title":"A","version":"1.0"},"types":[{"name":"Note","entry":"object","members":[]}],"services":[]}""";
        var right =
            """{"format":"1.0","info":{"title":"B","version":"1.0"},"types":[{"name":"Note","entry":"enum","underlying":"int32","members":[{"name":"A","value":0}]}],"services":[]}""";
        var findings = MergedDocumentRules.CheckCatalogMerge([left, right]);
        await Assert.That(findings.Any(f => f.Code == "merge-type-conflict")).IsTrue();
        await Assert
            .That(findings.First(f => f.Code == "merge-type-conflict").RuleId)
            .IsEqualTo("OT-CAT-090");
    }

    [Test]
    public async Task CatalogDriftRefusesARemovedTypeWithinAMajor()
    {
        var previous =
            """{"format":"1.0","info":{"title":"A","version":"1.0"},"types":[{"name":"Note","entry":"object","members":[]}],"services":[]}""";
        var current =
            """{"format":"1.0","info":{"title":"A","version":"1.1"},"types":[],"services":[]}""";
        var findings = MergedDocumentRules.CheckCatalogDrift(previous, current);
        await Assert.That(findings.Any(f => f.Code == "removed-type")).IsTrue();
        await Assert
            .That(findings.First(f => f.Code == "removed-type").RuleId)
            .IsEqualTo("OT-CAT-100");
    }

    private static readonly string Anonymous = File.ReadAllText(
        Path.Combine(Root, "conformance", "catalog", "anonymous.catalog.json")
    );

    // the fixture with the marker of the operation Ping of the service public taken off (OT-CAT-100: security is part of the signature)
    private static string WithoutTheMarker(string version) =>
        Anonymous
            .Replace(
                ", \"security\": { \"anonymous\": true } },\n        { \"name\": \"Register\"",
                " },\n        { \"name\": \"Register\"",
                StringComparison.Ordinal
            )
            .Replace(
                "\"version\": \"1.0\" }",
                $"\"version\": \"{version}\" }}",
                StringComparison.Ordinal
            );

    [Test]
    public async Task TheFixtureWithoutTheMarkerOfPingIsOneOperationShortOfTheMarker()
    {
        const string MARKER = "\"anonymous\": true";

        await Assert
            .That(WithoutTheMarker("1.0").Split(MARKER, StringSplitOptions.None).Length)
            .IsEqualTo(Anonymous.Split(MARKER, StringSplitOptions.None).Length - 1);
    }

    [Test]
    public async Task CatalogDriftRefusesAMarkerAddedToAnOperationWithinAMajor()
    {
        var findings = MergedDocumentRules.CheckCatalogDrift(WithoutTheMarker("1.0"), Anonymous);

        await Assert
            .That(string.Join("\n", findings.Select(f => f.Code + "@" + f.Path)))
            .IsEqualTo("changed-operation@/services/1/operations/0");
        await Assert.That(findings[0].RuleId).IsEqualTo("OT-CAT-100");
    }

    [Test]
    public async Task CatalogDriftRefusesAMarkerRemovedFromAnOperationWithinAMajor()
    {
        var findings = MergedDocumentRules.CheckCatalogDrift(Anonymous, WithoutTheMarker("1.0"));

        await Assert
            .That(string.Join("\n", findings.Select(f => f.Code + "@" + f.Path)))
            .IsEqualTo("changed-operation@/services/1/operations/0");
    }

    [Test]
    public async Task CatalogDriftAcceptsTheSameMarkerChangeAcrossAMajor()
    {
        await Assert
            .That(
                MergedDocumentRules.CheckCatalogDrift(
                    WithoutTheMarker("1.0"),
                    Anonymous.Replace(
                        "\"version\": \"1.0\" }",
                        "\"version\": \"2.0\" }",
                        StringComparison.Ordinal
                    )
                )
            )
            .IsEmpty();
        await Assert
            .That(MergedDocumentRules.CheckCatalogDrift(Anonymous, WithoutTheMarker("2.0")))
            .IsEmpty();
    }

    [Test]
    public async Task CatalogDriftAcceptsAnUnchangedAnonymousCatalog()
    {
        await Assert.That(MergedDocumentRules.CheckCatalogDrift(Anonymous, Anonymous)).IsEmpty();
    }

    private const string MINIMAL_CATALOG =
        """{"format":"1.0","info":{"title":"A","version":"1.0"},"types":[],"services":[]}""";

    [Test]
    [Arguments("""{"format":"1.0","info":""")]
    [Arguments("[]")]
    [Arguments("null")]
    [Arguments("")]
    [Arguments("""{"format":"1.0","format":"1.0"}""")]
    [Arguments("""{"\ud800":1}""")]
    public async Task CatalogMergeRefusesAFragmentThatIsNotAJsonObjectWithAFinding(string fragment)
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([MINIMAL_CATALOG, fragment]);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("schema");
        await Assert.That(findings[0].Message).Contains("fragment 1");
        await Assert.That(findings[0].RuleId).IsEqualTo("OT-CAT-090");
    }

    [Test]
    public async Task CatalogMergeRefusesFragmentsWithWronglyTypedFieldsWithoutThrowing()
    {
        var findings = MergedDocumentRules.CheckCatalogMerge([
            """{"format":1,"types":{"name":"x"},"services":[{"id":5}]}""",
            """{"format":"1.0","types":[{"name":7}],"services":{"id":"s"}}""",
        ]);

        await Assert.That(findings.Any(f => f.Code == "merge-format")).IsTrue();
    }

    [Test]
    [Arguments("""{"info":{"version":"1.0"},"types":""", MINIMAL_CATALOG, "previous")]
    [Arguments(MINIMAL_CATALOG, """{"info":{"version":""", "current")]
    [Arguments("[]", MINIMAL_CATALOG, "previous")]
    public async Task CatalogDriftRefusesADocumentThatIsNotAJsonObjectWithAFinding(
        string previous,
        string current,
        string which
    )
    {
        var findings = MergedDocumentRules.CheckCatalogDrift(previous, current);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Code).IsEqualTo("schema");
        await Assert.That(findings[0].Message).Contains(which);
        await Assert.That(findings[0].RuleId).IsEqualTo("OT-CAT-100");
    }

    [Test]
    public async Task CatalogDriftToleratesWronglyTypedFieldsWithoutThrowing()
    {
        var findings = MergedDocumentRules.CheckCatalogDrift(
            """{"info":[],"types":[{"name":3}],"services":[{"id":4}]}""",
            """{"info":{"version":2},"types":{},"services":5}"""
        );

        await Assert.That(findings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task MergedOpenApiToleratesAWronglyTypedRefAndTitleWithoutThrowing()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "Merged", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "A": { "title": 5, "$ref": 6 }
                }
              }
            }
            """;

        var findings = MergedDocumentRules.CheckMergedOpenApi(json);

        await Assert.That(findings.Any(f => f.Code == "unresolved-ref")).IsFalse();
    }

    [Test]
    [Arguments("null")]
    [Arguments("[]")]
    [Arguments("""{"a":1,"a":2}""")]
    [Arguments("""{"openapi":"3.2.0","components":{"schemas":{"A":{"x":1,"x":2}}}}""")]
    public async Task MergedOpenApiRefusesAnUnparsableDocumentWithAFindingOnEveryEntryPoint(
        string text
    )
    {
        var direct = MergedDocumentRules.CheckMergedOpenApi(text);
        var merged = new SpecValidator(
            new ValidationOptions { Kind = DocumentKind.Merged, IncludeLineColumn = false }
        ).Validate(text);

        await Assert.That(direct.Count).IsEqualTo(1);
        await Assert.That(direct[0].Code).IsEqualTo("schema");
        await Assert.That(direct[0].RuleId).IsEqualTo("OT-OAS-001");
        await Assert.That(merged.IsValid).IsFalse();
    }

    [Test]
    [Arguments("""{"openapi":5,"info":{"title":"x","version":"1"},"paths":{}}""")]
    [Arguments(
        """{"openapi":"3.2.0","info":{"title":"x","version":"1"},"paths":{"/a":{"get":{"operationId":5,"responses":{"200":{"description":"ok"}}}}}}"""
    )]
    [Arguments(
        """{"openapi":"3.2.0","info":{"title":"x","version":"1"},"paths":{"/a":{"get":{"responses":{"200":{"$ref":5}}}}}}"""
    )]
    [Arguments(
        """{"openapi":"3.2.0","info":{"title":"x","version":"1"},"paths":{"/a/{id}":{"get":{"parameters":[{"in":5,"name":"id"},{"in":"path","name":6}],"responses":{"200":{"description":"ok"}}}}}}"""
    )]
    public async Task AWronglyTypedOpenApiFieldIsAFindingOnEveryEntryPointNeverAThrow(string text)
    {
        var plain = new SpecValidator(new ValidationOptions { IncludeLineColumn = false }).Validate(
            text
        );
        var merged = new SpecValidator(
            new ValidationOptions { Kind = DocumentKind.Merged, IncludeLineColumn = false }
        ).Validate(text);

        await Assert.That(plain.IsValid).IsFalse();
        await Assert.That(merged.IsValid).IsFalse();
    }

    [Test]
    [Arguments("{\"\\ud800\":1}")]
    public async Task ADocumentWithAnUnpairedSurrogateKeyIsAFindingNotAThrow(string text)
    {
        var result = new SpecValidator().Validate(text);

        await Assert.That(result.IsValid).IsFalse();
    }

    [Test]
    public async Task AMergedKindCatalogIsCheckedWithTheCatalogRules()
    {
        // the output of a catalog merge is a catalog; OT-CAT-090 compares fragments, so it has its own entry point
        var validator = new SpecValidator(
            new ValidationOptions { Kind = DocumentKind.Merged, IncludeLineColumn = false }
        );
        var broken = MINIMAL_CATALOG.Replace(
            "\"types\":[]",
            "\"types\":[{\"name\":\"Note\"}]",
            StringComparison.Ordinal
        );

        await Assert.That(validator.Validate(MINIMAL_CATALOG).IsValid).IsTrue();
        await Assert.That(validator.Validate(broken).IsValid).IsFalse();
    }

    [Test]
    public async Task AWarningDoesNotFailIsValidAndAnErrorDoes()
    {
        var warning = new Finding("advice", "/info", "consider a longer title")
        {
            Severity = FindingSeverity.Warning,
        };
        var error = new Finding("schema", string.Empty, "broken");

        await Assert.That(new ValidationResult(DocumentKind.Catalog, [warning]).IsValid).IsTrue();
        await Assert
            .That(new ValidationResult(DocumentKind.Catalog, [warning, error]).IsValid)
            .IsFalse();
        await Assert.That(new ValidationResult(DocumentKind.Catalog, []).IsValid).IsTrue();
    }

    [Test]
    public async Task TwoComponentsWithTheSameMembersInADifferentOrderAreTheSameShape()
    {
        var json = """
            {
              "openapi": "3.2.0",
              "info": { "title": "Merged", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Note": {
                    "title": "Note",
                    "type": "object",
                    "properties": { "id": { "type": "string" }, "text": { "type": "string" } }
                  },
                  "Note2": {
                    "title": "Note",
                    "properties": { "text": { "type": "string" }, "id": { "type": "string" } },
                    "type": "object"
                  }
                }
              }
            }
            """;

        var findings = MergedDocumentRules.CheckMergedOpenApi(json);

        await Assert.That(findings.Any(f => f.Code == "duplicate-dto-shape")).IsFalse();
    }

    [Test]
    public async Task ASizeLimitOfIntMaxValueDoesNotOverflowTheBoundedStreamRead()
    {
        var bytes = Encoding.UTF8.GetBytes(Rich);
        using var stream = new MemoryStream(bytes);

        var result = new SpecValidator(
            new ValidationOptions { MaxDocumentBytes = int.MaxValue }
        ).Validate(stream);

        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task ASizeLimitRefusesADocumentThatExceedsIt()
    {
        var result = new SpecValidator(new ValidationOptions { MaxDocumentBytes = 8 }).Validate(
            Rich
        );
        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Findings[0].Message).Contains("the limit is 8");
    }

    [Test]
    public async Task ASizeLimitRefusesAStreamBeforeCopyingItWhole()
    {
        const int limit = 1024;
        using var stream = new EndlessStream(64 * 1024 * 1024);
        var result = new SpecValidator(new ValidationOptions { MaxDocumentBytes = limit }).Validate(
            stream
        );
        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Findings[0].Message).Contains("the limit is 1024");
        await Assert.That(stream.BytesRead).IsLessThanOrEqualTo(limit + 1);
    }

    [Test]
    public async Task ASizeLimitAcceptsAStreamExactlyAtTheLimit()
    {
        var bytes = Encoding.UTF8.GetBytes(Rich);
        using var stream = new MemoryStream(bytes);
        var result = new SpecValidator(
            new ValidationOptions { MaxDocumentBytes = bytes.Length }
        ).Validate(stream);
        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task TheSchemaEngineEvaluatesThePackedOpenApiSchema()
    {
        var findings = new OpenApiValidator().Check(MINIMAL_OPEN_API);
        await Assert
            .That(string.Join("\n", findings.Select(f => f.ToString())))
            .IsEqualTo(string.Empty);
    }

    [Test]
    public async Task SpecAssertAcceptsTheRichCatalogAndAPath()
    {
        SpecAssert.IsValid(Rich);
        SpecAssert.IsValid(Path.Combine(Root, "conformance", "catalog", "rich.catalog.json"));
        await Assert
            .That(File.Exists(Path.Combine(Root, "conformance", "catalog", "rich.catalog.json")))
            .IsTrue();
    }

    [Test]
    public async Task SpecAssertThrowsAReadableListingForABrokenCatalog()
    {
        var broken = """
            {
              "format": "1.0",
              "info": { "title": "x", "version": "1.0" },
              "types": [{
                "name": "Note",
                "entry": "object",
                "members": [{ "name": "id", "type": "int32", "position": 0, "order": -1 }]
              }],
              "services": []
            }
            """;
        SpecValidationException? error = null;
        try
        {
            SpecAssert.IsValid(broken);
        }
        catch (SpecValidationException e)
        {
            error = e;
        }

        await Assert.That(error).IsNotNull();
        await Assert.That(error!.Message).Contains("negative-order");
        await Assert.That(error.Message).Contains("OT-WIRE-523");
        await Assert.That(error.Message).Contains("@");
        await Assert.That(error.Findings.Count).IsGreaterThan(0);
        await Assert.That(error.Findings.Any(f => f.Line is > 0)).IsTrue();
    }

    [Test]
    public async Task SpecFileValidatorRefusesAPathOutsideTheProjectDirectory()
    {
        var folder = Path.Combine(
            AppContext.BaseDirectory,
            "ot-val-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(folder);
        try
        {
            var findings = SpecFileValidator.Check(folder, ["../outside.json"]);
            await Assert.That(findings.Any(f => f.Finding.Code == "path")).IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

/// <summary>A forward-only stream of spaces of a fixed length that counts the bytes handed out.</summary>
internal sealed class EndlessStream(long length) : Stream
{
    private long _position;

    public long BytesRead => _position;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = (int)Math.Min(count, length - _position);
        buffer.AsSpan(offset, n).Fill((byte)' ');
        _position += n;
        return n;
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();
}
