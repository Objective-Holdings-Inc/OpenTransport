// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using OpenTransport.Validation.Testing;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// Section G: a catalog and an OpenAPI document never need a host or a port to be valid. The catalog side is the
/// closed key list of OT-CAT-001 (no <c>servers</c>, host or address key exists) and the relative-path rule of
/// OT-CAT-070 (a <c>mount</c> or pattern with a scheme, an authority or a port is <c>invalid-pattern</c>; the
/// refusal vector <c>invalid-pattern.mount-with-a-scheme</c> states one). The OpenAPI side is that
/// <c>servers</c> is optional and a host in it is data, not a finding.
/// </summary>
internal sealed class NoHostOrPortTests
{
    private static readonly SpecValidator Validator = new(
        new ValidationOptions { IncludeLineColumn = false }
    );

    private static string OpenApi(string serversMember) =>
        $$"""
            {
              "openapi": "3.2.0",
              "info": { "title": "Ping", "version": "1.0.0" },
              {{serversMember}}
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

    private static string Catalog(string extraRootMember, string mount) =>
        $$"""
            {
              "format": "1.0",
              "info": { "title": "Example API", "version": "1.0" },
              {{extraRootMember}}
              "types": [],
              "services": [
                { "id": "ping", "mount": "{{mount}}", "hubs": [], "operations": [] }
              ]
            }
            """;

    [Test]
    public async Task AnOpenApiDocumentWithNoServersIsValid()
    {
        var result = Validator.Validate(OpenApi(string.Empty));

        await Assert.That(result.Kind).IsEqualTo(DocumentKind.OpenApi32);
        await Assert.That(result.IsValid).IsTrue();
        SpecAssert.IsValid(OpenApi(string.Empty));
    }

    [Test]
    [Arguments("""{ "url": "/" }""")]
    [Arguments("""{ "url": "{base}", "variables": { "base": { "default": "/" } } }""")]
    [Arguments("""{ "url": "https://example.test:8443/api" }""")]
    public async Task AnOpenApiServersEntryIsValidWhetherItIsRelativeAnInjectedBaseOrAHost(
        string server
    )
    {
        var text = OpenApi($"\"servers\": [{server}],");

        var result = Validator.Validate(text);

        await Assert.That(result.Findings.Select(f => f.Code)).IsEmpty();
        await Assert.That(result.IsValid).IsTrue();
        SpecAssert.IsValid(text);
    }

    [Test]
    [Arguments("servers")]
    [Arguments("host")]
    [Arguments("baseAddress")]
    [Arguments("baseUrl")]
    [Arguments("port")]
    public async Task ACatalogHasNoKeyThatCouldCarryAHostOrAPort(string key)
    {
        var text = Catalog($"\"{key}\": \"https://example.test:8443\",", "ping");

        var result = Validator.Validate(text);

        await Assert.That(result.IsValid).IsFalse();
        await Assert.That(result.Findings.Select(f => f.Code)).Contains("schema");
        await Assert.That(result.Findings.Select(f => f.Path)).Contains("/" + key);
    }

    [Test]
    [Arguments("https://localhost:4433/ping")]
    [Arguments("localhost:4433/ping")]
    [Arguments("//localhost/ping")]
    [Arguments("ping:4433")]
    public async Task AMountThatNamesASchemeAnAuthorityOrAPortIsInvalidPattern(string mount)
    {
        var result = Validator.Validate(Catalog(string.Empty, mount));

        await Assert.That(result.IsValid).IsFalse();
        await Assert
            .That(result.Findings.Single(f => f.Path == "/services/0/mount").Code)
            .IsEqualTo("invalid-pattern");
    }

    [Test]
    public async Task ACatalogWithAPlainRelativeMountIsValidWithNoHostAnywhere()
    {
        var result = Validator.Validate(Catalog(string.Empty, "ping"));

        await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task TheCommittedCatalogsNameNoHostOrPort()
    {
        var root = Path.Combine(FindRoot(), "conformance", "catalog");
        foreach (var path in Directory.EnumerateFiles(root, "*.catalog.json"))
        {
            var text = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            var document = JsonNode.Parse(text)!.AsObject();

            await Assert.That(document.Select(p => p.Key)).DoesNotContain("servers");
            await Assert.That(text).DoesNotContain("localhost");
            await Assert.That(text).DoesNotContain("127.0.0.1");
            await Assert.That(text).DoesNotContain("://");
        }
    }

    [Test]
    public async Task NoNormativeOrDesignTextGivesALoopbackUrlOrAUrlWithAFixedPort()
    {
        var root = FindRoot();
        var files = Directory
            .EnumerateFiles(Path.Combine(root, "spec"), "*.md")
            .Concat(
                Directory.EnumerateFiles(
                    Path.Combine(root, "docs"),
                    "*.md",
                    SearchOption.AllDirectories
                )
            )
            .Append(Path.Combine(root, "README.md"))
            .Append(Path.Combine(root, "DESIGN-LOCK.md"));
        foreach (var path in files)
        {
            var text = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            var name = Path.GetRelativePath(root, path);

            // prose may name or forbid localhost; a URL that gives a loopback host is what a reader could copy
            await Assert
                .That(
                    System.Text.RegularExpressions.Regex.IsMatch(
                        text,
                        @"://(localhost|127\.0\.0\.1)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase
                    )
                )
                .IsFalse()
                .Because(name);
            await Assert
                .That(System.Text.RegularExpressions.Regex.IsMatch(text, @"://[^\s`/]+:\d{2,5}"))
                .IsFalse()
                .Because(name);
        }
    }

    private static string FindRoot()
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

        throw new InvalidOperationException("no spec/catalog.md above the test binary");
    }
}
