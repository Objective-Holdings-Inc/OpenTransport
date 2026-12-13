// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Linq;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The text checks of the OpenAPI validator read a pattern as ECMA-262 does: <c>$</c> is the end of the text,
/// not a line feed before it, and a digit is an ASCII digit.
/// </summary>
internal sealed class PatternTextTests
{
    private const string DOCUMENT = """
        {
          "openapi": "VERSION",
          "info": { "title": "Ping", "version": "1.0.0" },
          "paths": {
            "/ping": {
              "get": {
                "operationId": "ping",
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": { "MEDIA": { "schema": { "type": "string" } } }
                  }
                }
              }
            }
          }
        }
        """;

    private static string Document(string version, string media) =>
        DOCUMENT
            .Replace("VERSION", version, StringComparison.Ordinal)
            .Replace("MEDIA", media, StringComparison.Ordinal);

    [Test]
    public async Task TheDocumentWithAPlainVersionAndMediaTypeIsClean()
    {
        var findings = new OpenApiValidator().Check(Document("3.2.0", "application/json"));
        await Assert.That(string.Join("\n", findings)).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("3.2.0\\n")]
    [Arguments("3.2.\\u09ea")]
    [Arguments("3.2.\\u0660")]
    public async Task AVersionWithALineFeedAtTheEndOrANonAsciiDigitIsNotOpenApi32(string version)
    {
        var findings = new OpenApiValidator().Check(Document(version, "application/json"));
        await Assert
            .That(findings.Any(f => f.Code == "unsupported-openapi" && f.Path == "/openapi"))
            .IsTrue();
    }

    [Test]
    public async Task AMediaTypeWithALineFeedAtTheEndIsRefused()
    {
        var findings = new OpenApiValidator().Check(Document("3.2.0", "application/json\\n"));
        await Assert
            .That(
                findings.Any(f =>
                    f.Code == "invalid-media-type"
                    && f.Path == "/paths/~1ping/get/responses/200/content/application~1json\n"
                )
            )
            .IsTrue();
    }
}
