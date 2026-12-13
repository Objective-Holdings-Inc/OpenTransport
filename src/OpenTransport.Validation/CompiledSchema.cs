using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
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

    /// <summary>The longest JSON pointer, in UTF-8 bytes, to a value that the engine's results can describe.</summary>
    /// <remarks>
    /// Measured on Corvus.Text.Json 5.8.14: the collector writes the pointer of each value it describes into a buffer of
    /// 4,096 bytes (<c>ArgumentException</c>, "Destination is too short", from <c>AppendToDocumentEvaluationPath</c>). A
    /// pointer of 4,096 bytes or less always passes (a single name of 4,095 bytes, for one-, two- and three-byte characters
    /// alike, and any path of several names that adds up to 4,096); a longer one may throw, and some do not (6,002 bytes
    /// throw, 7,002 and 8,002 pass), so every longer pointer is refused. A name is counted as a segment of a pointer (a `~` or a `/` is
    /// two bytes), which is never less, and a segment takes a `/` before it.
    /// </remarks>
    internal const int MAX_DESCRIBED_POINTER_BYTES = 4096;

    /// <summary>The longest member name, in UTF-8 bytes, the engine's results can describe: the pointer to it is the name and a slash.</summary>
    internal const int MAX_DESCRIBED_NAME_BYTES = MAX_DESCRIBED_POINTER_BYTES - 1;

    /// <summary>The most evaluations (subschemas of a schema a caller gave times the values of a document) that are made for one document.</summary>
    internal const long MAX_EVALUATION_WORK = 1_000_000_000;

    /// <summary>The most evaluations whose results are collected: the collector holds one result for each, failed or not.</summary>
    internal const long MAX_COLLECTED_WORK = 20_000_000;

    /// <summary>The most characters of pointers the values of a document may have in all when the results are to be described: the collector keeps at least one pointer for each value.</summary>
    internal const long MAX_COLLECTED_TEXT = 64 * 1024 * 1024;

    /// <summary>The most characters of the locations and messages of the failures that are made into text for one document.</summary>
    internal const long MAX_FAILURE_TEXT = 16 * 1024 * 1024;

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

    // How many subschemas a schema a caller gave stands for, each counted for each way it is reached (SuppliedSchema); 0 for
    // a schema this library carries, whose work is not bounded by the document.
    private readonly long _expansion;

    private CompiledSchema(JsonSchemaEvaluator evaluator, long expansion)
    {
        _evaluator = evaluator;
        _expansion = expansion;
    }

    /// <summary>Compiles a schema text that this library carries or a tool reads from its own repository.</summary>
    /// <exception cref="ArgumentException">
    /// The text is not JSON, or is not a schema this engine compiles: a reference to a document nobody gives, a
    /// pattern that is not an ECMA-262 regular expression.
    /// </exception>
    public static CompiledSchema FromText(string text)
    {
        try
        {
            return new(JsonSchemaEvaluator.Compile(text, Draft202012), 0);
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
    }

    /// <summary>Compiles a schema text a caller gives, after <see cref="SuppliedSchema"/> has judged it.</summary>
    /// <exception cref="ArgumentException">
    /// The text is over a limit of <see cref="SuppliedSchema"/> (size, depth, one strict JSON form, the forms it may use, a
    /// loop of references, the chain and the expansion of its subschemas), or is not a schema this engine compiles.
    /// </exception>
    public static CompiledSchema FromSuppliedText(string text) =>
        FromJudgedText(text, allowLoops: false);

    /// <summary>
    /// Compiles a schema file of this repository, after <see cref="SuppliedSchema"/> has judged it: the same limits, and a
    /// recursive schema is allowed, because a reviewed file may describe a recursive document.
    /// </summary>
    /// <exception cref="ArgumentException">As <see cref="FromSuppliedText"/>, except for a loop of references.</exception>
    public static CompiledSchema FromRepositoryText(string text) =>
        FromJudgedText(text, allowLoops: true);

    private static CompiledSchema FromJudgedText(string text, bool allowLoops)
    {
        // judged before the engine reads a byte: its compiler recurses and cannot refuse a text it has begun
        var (refusal, expanded) = SuppliedSchema.Judge(text, allowLoops);
        if (refusal is not null)
        {
            throw new ArgumentException(
                "the schema text does not compile: " + refusal,
                nameof(text)
            );
        }

        return new CompiledSchema(FromText(text)._evaluator, expanded);
    }

    /// <summary>The JSON Schema 2020-12 meta-schema the library carries.</summary>
    public static CompiledSchema MetaSchema202012() =>
        new(JsonSchemaEvaluator.CompileFromUri(META_SCHEMA_202012, Draft202012), 0);

    /// <summary>True when the document conforms.</summary>
    /// <param name="json">The document, well-formed JSON.</param>
    /// <param name="maxDepth">The nesting depth the document is read at: the limit the caller's gate already enforced.</param>
    /// <exception cref="SchemaEvaluationException">The engine cannot evaluate the schema against the document.</exception>
    public bool IsValid(string json, int maxDepth)
    {
        using var document = Parse(json, maxDepth);
        var root = document.RootElement;
        return Evaluate(in root, null);
    }

    /// <summary>The assertions <paramref name="json"/> fails, empty when it conforms.</summary>
    /// <param name="json">The document, well-formed JSON.</param>
    /// <param name="maxDepth">The nesting depth the document is read at: the limit the caller's gate already enforced.</param>
    /// <remarks>
    /// The verdict comes first and needs no results, so a document that conforms costs no result collection. The
    /// engine's collector writes the name of each member it describes into a buffer of its own, which a name of more
    /// than <see cref="MAX_DESCRIBED_POINTER_BYTES"/> bytes may not fit (<c>ArgumentException</c> from the collector, a
    /// throw on the input of a stranger). A document that fails the schema and holds such a pointer is therefore
    /// one failure at the document that says so, instead of the failures the collector cannot describe.
    /// </remarks>
    /// <exception cref="SchemaEvaluationException">The engine cannot evaluate the schema against the document.</exception>
    public IReadOnlyList<SchemaFailure> Failures(string json, int maxDepth)
    {
        using var document = Parse(json, maxDepth);
        var root = document.RootElement;
        // the work of a schema a caller gave is bounded by its size and the document's: a result is kept for each evaluation
        (long Values, int LongestPointer, long PointerBytes)? survey = null;
        long work = 0;
        if (_expansion > 0)
        {
            var counted = Survey(json, maxDepth);
            survey = counted;
            work = _expansion * counted.Values;
            if (work > MAX_EVALUATION_WORK)
            {
                return
                [
                    Refused(
                        $"the schema ({_expansion.ToString(CultureInfo.InvariantCulture)} subschemas) and the document ({counted.Values.ToString(CultureInfo.InvariantCulture)} values) make more than {MAX_EVALUATION_WORK.ToString(CultureInfo.InvariantCulture)} evaluations"
                    ),
                ];
            }
        }

        if (Evaluate(in root, null))
        {
            return [];
        }

        survey ??= Survey(json, maxDepth);
        if (survey.Value.LongestPointer > MAX_DESCRIBED_POINTER_BYTES)
        {
            return
            [
                Refused(
                    $"a value of the document is at a JSON pointer of {survey.Value.LongestPointer.ToString(CultureInfo.InvariantCulture)} bytes and the results of the schema can describe at most {MAX_DESCRIBED_POINTER_BYTES.ToString(CultureInfo.InvariantCulture)}"
                ),
            ];
        }

        if (work > MAX_COLLECTED_WORK)
        {
            return
            [
                Refused(
                    $"the schema and the document make more than {MAX_COLLECTED_WORK.ToString(CultureInfo.InvariantCulture)} evaluations, more than the results can describe"
                ),
            ];
        }

        // the results keep a pointer for each evaluation, and a value is evaluated at least once: the pointers of the values alone
        // are the least text the collector holds
        if (survey.Value.PointerBytes > MAX_COLLECTED_TEXT)
        {
            return
            [
                Refused(
                    $"the pointers of the values of the document are more than {MAX_COLLECTED_TEXT.ToString(CultureInfo.InvariantCulture)} characters, more than the results can describe"
                ),
            ];
        }

        using var collector = JsonSchemaResultsCollector.CreateUnrented(
            JsonSchemaResultsLevel.Detailed,
            INITIAL_RESULT_CAPACITY
        );
        var failures = new List<SchemaFailure>();
        long text = 0;
        try
        {
            _ = Evaluate(in root, collector);
            foreach (var result in collector.EnumerateResults())
            {
                if (!result.IsMatch)
                {
                    var failure = new SchemaFailure(
                        result.GetDocumentEvaluationLocationText(),
                        result.GetSchemaEvaluationLocationText(),
                        result.GetEvaluationLocationText(),
                        result.GetMessageText()
                    );
                    text +=
                        failure.InstanceLocation.Length
                        + failure.SchemaLocation.Length
                        + failure.EvaluationPath.Length
                        + failure.Message.Length;
                    if (text > MAX_FAILURE_TEXT)
                    {
                        return
                        [
                            Refused(
                                $"the failures of the document name more than {MAX_FAILURE_TEXT.ToString(CultureInfo.InvariantCulture)} characters of locations, more than the results can describe"
                            ),
                        ];
                    }

                    failures.Add(failure);
                }
            }
        }
        catch (ArgumentException e)
        {
            // The collector writes each location it describes into a buffer of its own and throws this when one does not fit. The
            // document side is measured above; the places in the schema (the path of keywords and names, and of the references
            // followed) fit in no length that was measured to hold (a path of 4,080 bytes failed, one of 4,149 did not), so what
            // the collector throws for a location is one refusal of the document, and nothing else is caught here.
            return
            [
                Refused(
                    $"the results of the schema cannot describe the failures of the document: a location of the document or of the schema does not fit the buffer of the engine's results ({e.Message})"
                ),
            ];
        }

        return failures;
    }

    // a failure of the document as a whole, with no location in the schema: it names no keyword
    private static SchemaFailure Refused(string message) =>
        new(string.Empty, string.Empty, string.Empty, message, IsRefusal: true);

    // The engine's own overload for text reads it with the default depth limit of its reader (64 levels), whatever
    // limit the caller's gate passed the document at, and throws a reader exception for a document between the two.
    // The document is therefore parsed here, at the depth the caller allows, and the engine evaluates that element.
    private static ParsedJsonDocument<JsonElement> Parse(string json, int maxDepth) =>
        ParsedJsonDocument<JsonElement>.Parse(
            json,
            new JsonDocumentOptions { MaxDepth = maxDepth }
        );

    // The values of the text, and the most bytes the JSON pointer to a value of it takes: the UTF-8 bytes of each name on its
    // way, one more for each `~` and `/` of a name (a pointer writes them as two), and a slash before each segment. The text is
    // well-formed JSON read at `maxDepth`.
    private static (long Values, int LongestPointer, long PointerBytes) Survey(
        string json,
        int maxDepth
    )
    {
        var reader = new System.Text.Json.Utf8JsonReader(
            Encoding.UTF8.GetBytes(json),
            new System.Text.Json.JsonReaderOptions { MaxDepth = maxDepth }
        );
        long values = 0;
        long total = 0;
        var longest = 0;
        // each open container: the length of its pointer, and the index its next item has when it is an array
        var open = new Stack<(int Pointer, int Next)>();
        var segment = 0;
        while (reader.Read())
        {
            var token = reader.TokenType;
            if (token == System.Text.Json.JsonTokenType.PropertyName)
            {
                segment = 1 + PointerNameBytes(ref reader);
                continue;
            }

            if (
                token
                is System.Text.Json.JsonTokenType.EndObject
                    or System.Text.Json.JsonTokenType.EndArray
            )
            {
                _ = open.Pop();
                continue;
            }

            values++;
            var pointer = 0;
            if (open.Count > 0)
            {
                var (container, next) = open.Pop();
                if (next >= 0)
                {
                    // an item of an array
                    pointer = container + 1 + DigitsOf(next);
                    open.Push((container, next + 1));
                }
                else
                {
                    pointer = container + segment;
                    open.Push((container, next));
                }
            }

            longest = Math.Max(longest, pointer);
            total += pointer;
            if (token is System.Text.Json.JsonTokenType.StartObject)
            {
                open.Push((pointer, -1));
            }
            else if (token is System.Text.Json.JsonTokenType.StartArray)
            {
                open.Push((pointer, 0));
            }
        }

        return (values, longest, total);
    }

    private static int DigitsOf(int number)
    {
        var digits = 1;
        for (var rest = number; rest >= 10; rest /= 10)
        {
            digits++;
        }

        return digits;
    }

    // The bytes a name takes as a segment of a pointer: its UTF-8 bytes, and one more for each `~` and `/`.
    private static int PointerNameBytes(ref System.Text.Json.Utf8JsonReader reader)
    {
        if (reader.ValueIsEscaped && DocumentGate.HasUnpairedSurrogateEscape(reader.ValueSpan))
        {
            // no text can be read from the name, and its raw bytes are never fewer than the bytes of any text it stands for
            var raw = reader.ValueSpan;
            return raw.Length + raw.Count((byte)'~') + raw.Count((byte)'/');
        }

        if (reader.ValueIsEscaped)
        {
            var name = reader.GetString()!;
            var length = Encoding.UTF8.GetByteCount(name);
            foreach (var c in name)
            {
                if (c is '~' or '/')
                {
                    length++;
                }
            }

            return length;
        }

        var span = reader.ValueSpan;
        return span.Length + span.Count((byte)'~') + span.Count((byte)'/');
    }

    // The engine compiles a schema whose references loop without consuming the document ({"$ref":"#"}) and
    // throws its evaluation exception only when it evaluates one, and it matches a pattern with a time limit of
    // its own. Those faults belong to the schema text, so each leaves as the schema's own exception type with the
    // engine's exception inside.
    private bool Evaluate(in JsonElement root, JsonSchemaResultsCollector? collector)
    {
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
    string Message,
    bool IsRefusal = false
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
