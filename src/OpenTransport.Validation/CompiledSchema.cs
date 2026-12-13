// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Corvus.Text.Json;
using Corvus.Text.Json.RuntimeEvaluator;

namespace OpenTransport.Validation;

/// <summary>A JSON Schema 2020-12 compiled once, and the assertions a document fails against it.</summary>
/// <remarks>
/// Each instance owns its own compiled evaluator: nothing is shared through a process-wide cache, so two
/// schema texts with the same <c>$id</c> never see each other's rules, and an instance retains only its own
/// compiled program for as long as it is referenced. An instance is safe to use from several threads.
/// </remarks>
internal sealed class CompiledSchema
{
    private const string META_SCHEMA_202012 = "https://json-schema.org/draft/2020-12/schema";

    // The number of results the collector makes room for before it grows; a size hint only.
    private const int INITIAL_RESULT_CAPACITY = 64;

    // 2020-12 as written: format is an annotation, no reference is fetched from a file or over the network
    // (no resolver is given; only the standard meta-schemas the library embeds resolve), and the schema is
    // interpreted, never compiled to code at run time, so a JIT, a Native AOT and a WebAssembly host give
    // the same answers.
    private static readonly JsonSchemaEvaluatorOptions Draft202012 = new()
    {
        DefaultDialect = JsonSchemaDialect.Draft202012,
        AssertFormat = false,
        CodeGeneration = JsonSchemaCodeGeneration.Disabled,
    };

    private readonly JsonSchemaEvaluator _evaluator;

    private CompiledSchema(JsonSchemaEvaluator evaluator) => _evaluator = evaluator;

    /// <summary>Compiles a schema text.</summary>
    /// <exception cref="ArgumentException">
    /// The text is not JSON, holds an unpaired surrogate escape in a string the engine reads, or is not a schema
    /// this engine compiles: a reference to a document nobody gives, a pattern that is not an ECMA-262 regular
    /// expression.
    /// </exception>
    public static CompiledSchema FromText(string text)
    {
        try
        {
            return new(JsonSchemaEvaluator.Compile(text, Draft202012));
        }
        catch (JsonException e)
        {
            throw new ArgumentException(
                "the schema text does not compile: it is not JSON (" + e.Message + ")",
                nameof(text),
                e
            );
        }
        catch (JsonSchemaCompilationException e)
        {
            throw new ArgumentException(
                "the schema text does not compile: " + e.Message,
                nameof(text),
                e
            );
        }
        catch (InvalidOperationException e)
        {
            // Corvus.Text.Json's reader throws InvalidOperationException, not a JsonException, when the
            // compiler unescapes a string holding an unpaired surrogate escape ("\ud800", "\udc00") in a
            // keyword it reads: a pattern, a property name, an enum value. Such a text is not one strict JSON
            // form, so it is refused like text that is not JSON. The exception type does not say which fault
            // it was, so the message does not claim one: the reader's own message is the inner text.
            throw new ArgumentException(
                "the schema text does not compile: the engine refused it (" + e.Message + ")",
                nameof(text),
                e
            );
        }
    }

    /// <summary>The JSON Schema 2020-12 meta-schema the library carries.</summary>
    public static CompiledSchema MetaSchema202012() =>
        new(JsonSchemaEvaluator.CompileFromUri(META_SCHEMA_202012, Draft202012));

    /// <summary>True when the document conforms.</summary>
    /// <param name="json">The document, well-formed JSON.</param>
    /// <param name="maxDepth">The nesting depth the document is read at: the limit the caller's gate already enforced.</param>
    /// <exception cref="SchemaEvaluationException">The engine cannot evaluate the schema against the document.</exception>
    public bool IsValid(string json, int maxDepth) => Evaluate(json, maxDepth, null);

    /// <summary>The assertions <paramref name="json"/> fails, empty when it conforms.</summary>
    /// <param name="json">The document, well-formed JSON.</param>
    /// <param name="maxDepth">The nesting depth the document is read at: the limit the caller's gate already enforced.</param>
    /// <exception cref="SchemaEvaluationException">The engine cannot evaluate the schema against the document.</exception>
    public IReadOnlyList<SchemaFailure> Failures(string json, int maxDepth)
    {
        using var collector = JsonSchemaResultsCollector.CreateUnrented(
            JsonSchemaResultsLevel.Detailed,
            INITIAL_RESULT_CAPACITY
        );
        if (Evaluate(json, maxDepth, collector))
        {
            return [];
        }

        var failures = new List<SchemaFailure>();
        foreach (var result in collector.EnumerateResults())
        {
            if (!result.IsMatch)
            {
                failures.Add(
                    new SchemaFailure(
                        result.GetDocumentEvaluationLocationText(),
                        result.GetSchemaEvaluationLocationText(),
                        result.GetEvaluationLocationText(),
                        result.GetMessageText()
                    )
                );
            }
        }

        return failures;
    }

    // The engine compiles a schema whose references loop without consuming the document ({"$ref":"#"}) and
    // throws its evaluation exception only when it evaluates one, and it matches a pattern with a time limit of
    // its own. Those faults belong to the schema text, so each leaves as the schema's own exception type with the
    // engine's exception inside.
    //
    // The engine's own overload for text reads it with the default depth limit of its reader (64 levels), whatever
    // limit the caller's gate passed the document at, and throws a reader exception for a document between the two.
    // The document is therefore parsed here, at the depth the caller allows, and the engine evaluates that element.
    private bool Evaluate(string json, int maxDepth, JsonSchemaResultsCollector? collector)
    {
        using var document = ParsedJsonDocument<JsonElement>.Parse(
            json,
            new JsonDocumentOptions { MaxDepth = maxDepth }
        );
        var root = document.RootElement;
        try
        {
            return _evaluator.Evaluate(in root, collector);
        }
        catch (JsonSchemaEvaluationException e)
        {
            throw new SchemaEvaluationException(
                "the schema text cannot be evaluated: " + e.Message,
                e
            );
        }
        catch (RegexMatchTimeoutException e)
        {
            // a pattern of the schema that does not finish on the document: the schema's fault, like a loop of references
            throw new SchemaEvaluationException(
                "the schema text cannot be evaluated: a pattern did not finish matching in time",
                e
            );
        }
    }
}

/// <summary>The engine cannot evaluate a schema it compiled, for example one that recurses without consuming the document.</summary>
/// <remarks>
/// It is an <see cref="InvalidOperationException"/> so that the public checker documents one well-known type;
/// the spec tools in this repository catch this type to refuse the schema they were given.
/// </remarks>
internal sealed class SchemaEvaluationException : InvalidOperationException
{
    public SchemaEvaluationException() { }

    public SchemaEvaluationException(string message)
        : base(message) { }

    public SchemaEvaluationException(string message, Exception innerException)
        : base(message, innerException) { }
}

/// <summary>One failed result: where in the document, where in the schema, and the library's text.</summary>
internal sealed record SchemaFailure(
    string InstanceLocation,
    string SchemaLocation,
    string EvaluationPath,
    string Message
)
{
    /// <summary>True when the result only decided the condition of an <c>if</c>, which is no fault of the document.</summary>
    public bool IsCondition =>
        EvaluationPath.Contains("/if/", StringComparison.Ordinal)
        || EvaluationPath.EndsWith("/if", StringComparison.Ordinal);

    /// <summary>
    /// The keyword that failed: the last segment of the schema location, or empty when that segment names a
    /// property or a definition rather than a keyword (the result then only reports that a subschema failed).
    /// </summary>
    public string Keyword
    {
        get
        {
            var segments = SchemaLocation.Split('/');
            if (segments.Length < 2)
            {
                return string.Empty;
            }

            return
                segments[^2] is "properties" or "$defs" or "patternProperties" or "dependentSchemas"
                ? string.Empty
                : segments[^1];
        }
    }
}
