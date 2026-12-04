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

    private const string MinimalOpenApi = """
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
        await Assert.That(SpecValidator.Detect(MinimalOpenApi)).IsEqualTo(DocumentKind.OpenApi32);
        var result = new SpecValidator(
            new ValidationOptions { IncludeLineColumn = false }
        ).Validate(MinimalOpenApi);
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
    public async Task JsonSchemaNetEvaluatesThePackedOpenApiSchema()
    {
        var findings = new OpenApiValidator().Check(MinimalOpenApi);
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
