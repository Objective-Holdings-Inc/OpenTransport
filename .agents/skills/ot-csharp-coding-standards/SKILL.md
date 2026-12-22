---
name: ot-csharp-coding-standards
description: C# standards for the tools, the validation library and their tests in this repository. USE FOR any .cs write or edit: naming, var, CancellationToken last, nullability, async, TUnit tests, Native AOT, csharpier.
---

# OpenTransport C# coding standards

Provenance: adapted from the `openserializers-csharp-coding-standards` skill of the OpenSerializers repository
(same owner, same naming rules), cut down to what this repository contains: the validation library
(`src/OpenTransport.Validation`, AOT and trim compatible, public API tracked by `PublicAPI.*.txt`), its test runner,
the MSBuild task of the test package (`src/OpenTransport.Validation.Testing`) and the command-line tools under
`tools/`, tested with TUnit and its built-in assertions. Rules about things this repository does not have (a
database, a hub framework, logging) are not part of it.

Binding contract: `AGENTS.md` (NO HACKS, "Findings are fixed, not deferred", rules 5, 7 and 10) and `DESIGN-LOCK.md`
(D9, Native AOT). The analyzers in `Directory.Build.props` and `.editorconfig` decide what the compiler enforces; this
skill says what to write so that they stay quiet. Where this text and the build disagree, the build wins and this
text is fixed in the same change.

## When to use

For any write, edit or refactor of a `*.cs` file in this repository. Read it before you write code and again before
you edit. File-based apps (`Scripts/*.cs`) follow it too.

## Rules

### 1. Naming is Microsoft C# naming, fixed

| Kind | Style | Example (an illustration) |
| --- | --- | --- |
| Namespaces, types, methods, properties, events, enum members | PascalCase | `DocumentGate`, `Finding` |
| Interfaces | `I` + PascalCase | `IFindingSink` |
| Type parameters | `T` + PascalCase | `TResult` |
| Locals, parameters | camelCase | `catalogPath` |
| Private instance fields | `_camelCase` | `_findings` |
| `static readonly` fields, any accessibility | PascalCase | `Utf8NoBom` |
| `const` fields, any accessibility, locals and parameters (the naming rule of `.editorconfig`, an error) | SCREAMING_SNAKE (CA1707 is off in `.editorconfig` for this reason) | `MAX_BYTES`, `DEFAULT_MAX_JSON_DEPTH` |
| Fields that are public or protected and not `const` | none: a field is `private` (or `internal` in a type that is a plain record of interop memory); the rule is an error | |
| Async methods | PascalCase with the `Async` suffix | `ValidateAsync` |

- Spec identifiers on the wire are lowerCamelCase (`AGENTS.md` rule 7); C# names are never taken from the wire
  form without the casing change of `spec/catalog.md` section 10.
- Never use Dart, Java or Python naming in C#. Never make a `static readonly` or a method SCREAMING to quiet a
  warning; name it by this table. If `.editorconfig` and this table disagree, stop and report it to the maintainer;
  a change to a naming rule needs their quoted permission, like any other change to an analyzer setting (section 6 of
  this skill).
- `dotnet build` reports IDE1006 for the field, `const` and member rules of `.editorconfig` (errors), so the build
  fails on a name that does not follow this table. The naming of local variables is not enforced by the
  build: the review checks it.

### 2. `var` for locals

Use `var` for local declarations, with the type visible on the right or obvious from the call. Write
`var findings = new List<Finding>();` or `List<Finding> findings = [];`. Do not write `byte[] x = ...` or
`string name = ...` for a local. A declaration with no initializer, or a deliberately different static type, is the
exception. The repository code is `var` throughout; match it.

### 3. Collections and strings

- Use collection expressions (`[]`), target-typed `new()` and `[.. a, .. b]`. Do not write `new T[] { }` where `[]`
  works.
- Prefer a raw string literal (`"""`) or one interpolated string over `+` concatenation for multi-line or
  multi-part text.
- A pattern known at compile time is a `[GeneratedRegex]` on a `partial` method, never `new Regex(...)` and never
  `RegexOptions.Compiled`.
- A pattern matched against untrusted input runs in linear time: every quantified part is followed by a literal, a class
  or the end that it cannot match; each repetition of a repeated group starts with a literal that the body cannot match
  before it (`/` in `PathPattern`); and a pattern that searches (no leading `^`) starts with a literal that none of its
  quantified parts can match (`{` in `RouteKey.Parameter`); or the pattern uses `RegexOptions.NonBacktracking`. The
  patterns of
  `ServiceRules.cs`, `RouteKey.cs` and `OpenApiValidator.cs` follow it. A pattern built at run time also has a match
  timeout, and untrusted text inside it goes through `Regex.Escape` (`tools/SlotsCheck/GuardPaths.cs` does both). A
  schema text and its `pattern` keywords are caller configuration, never taken from a stranger:
  `SuppliedSchema` (`src/OpenTransport.Validation/SuppliedSchema.cs`) judges the text before the engine reads it (size
  `SuppliedSchema.MAX_BYTES`, depth, keywords, references, patterns and the work of the references that expand) and
  `CompiledSchema` bounds the work of a validation and maps a slow match to a refusal. A
  `RegexMatchTimeoutException` is mapped to a specific refusal there, never caught and ignored.
- A regular expression never parses structured data (JSON, C# source): use the parser (`AGENTS.md`, NO HACKS).

### 4. Nullability

- `Nullable` is enabled and is an error (`TreatWarningsAsErrors`). Do not silence it with `!`, `#nullable disable`
  or `#pragma`; fix the type. A `null!` initialiser is a hack, so a member that must be set at construction is a
  constructor parameter or `required`.
- Check for `null` once, at the edge (`ArgumentNullException.ThrowIfNull`), and not again deeper in.
- Return an empty collection, never `null`, from a method that returns a collection.

### 5. Async and `CancellationToken`

- A public async method takes `CancellationToken cancellationToken` as its last parameter (CA1068) and forwards it
  to every awaited call that accepts one (CA2016). Use the named argument (`cancellationToken: cancellationToken`)
  where optional parameters sit in between.
- An async method is named `...Async` and returns `Task` or `ValueTask`; there is no `async void` outside an event
  handler. Do not block on a task (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`). Do not keep `async` on a
  method that awaits nothing (IDE0390 and IDE0391).
- A token source you own is disposed (`using var`). A test method that needs a token declares a trailing
  `CancellationToken` parameter, which TUnit supplies; do not create a source for it.
- Never discard a `Task`: await it, or hand it to an owner that awaits it and observes its fault. Never `catch`
  bare `Exception` to continue (CA1031). Throw the specific type, not a reserved one (CA2201), with a message that
  says what went wrong and with what value (an untrusted value is cut to a fixed length, see "Untrusted input").

### 6. Zero warnings on what you touch

`Directory.Build.props` sets `TreatWarningsAsErrors`, `AnalysisLevel` `latest-all` and `EnforceCodeStyleInBuild`,
so a warning is a failed build.

- Run `dotnet csharpier format .` once before you finish (it formats the whole tree: `git status` must show only
  files you changed), then `dotnet build OpenTransport.slnx`. Do not format or build on every edit.
- "Pre-existing" is no reason to leave a warning in a file you changed.
- Do not add a suppression (`#pragma`, `[SuppressMessage]`, `NoWarn`, a severity edit in `.editorconfig`) to get a
  green build (the repository-wide `NoWarn` of `Directory.Build.props` and the severities of `.editorconfig` are the
  maintainer's decision, recorded in `AGENTS.md`, "C# style baseline"). A suppression is a weakened check (`AGENTS.md`, NO HACKS); it needs the maintainer's quoted
  permission. The suppressions that are already in the tree stay (each has its reason in a comment or a `Justification`): `[SuppressMessage]`
  CA1819 in `src/OpenTransport.Validation.Testing/ValidateSpecTask.cs`, `NoWarn` NU5100 in that project file,
  `NoWarn` CA1515 and CA2007 in `tools/ValidatorWeb`, and `#pragma` CTJ001 in
  `tools/OpenTransport.Validation.Tests/RobustnessTests.cs`. Do not remove one without removing its cause, and do
  not copy one to a new place.
- The usual ones, which the build reports as a warning (an error here) or the IDE shows as a suggestion: IDE0011
  braces on every `if`, `else`, `for`, `foreach`, `while`, `using`, `lock`; IDE0300 `[]`; IDE0090 target-typed
  `new()`; IDE0060 unused parameter; IDE0052 and CS0169 dead members; CA1822 mark `static`; CA1852 seal a class with
  no subtype; IDE0044 `readonly` for a field that is never reassigned; CS0108 hides an inherited member (rename or
  `new` with a comment).
- File-scoped namespaces (IDE0161), `using` directives outside the namespace (IDE0065) and braces (IDE0011) are
  warnings in `.editorconfig`; the order of `using` directives comes from `dotnet csharpier format`.
  `ImplicitUsings` is on (the SDK's global usings): write any other `using` you need and none that the SDK adds.
- Expression-bodied members for a one-line method or property; no single-caller wrapper that only forwards to
  another method with the same signature.

### 7. Native AOT and trimming (design lock D9, `AGENTS.md` rule 10)

- The projects under `src/` set `IsAotCompatible` and `EnableTrimAnalyzer`. Code there has no reflection over types
  (`Type.GetType`, `Activator`, `MethodInfo.Invoke`, `dynamic`), no `System.Reflection.Emit`, no
  `RequiresUnreferencedCode` or `RequiresDynamicCode` API and no untyped `JsonSerializer.Serialize`. Use a source
  generator, a `[GeneratedRegex]`, or a hand-written reader and writer.
- A trim or AOT warning is fixed by removing the dynamic use, not by `[UnconditionalSuppressMessage]` and not by
  moving the project out of the AOT set. The one project that opts out (`OpenTransport.Validation.Testing`, which
  hosts the MSBuild task `ValidateSpecTask`) says so in its project file and keeps the library under it free of the
  opt-out.
- A command-line tool under `tools/` is not shipped as a library, but it still builds without a warning and avoids
  reflection where a plain call does the same.
- Public API of a shipped library is declared in `PublicAPI.Unshipped.txt`; adding a public member without the line
  fails the build. Keep new types `internal` unless a consumer needs them.

### 8. Untrusted input (`src/`, `tools/`)

The validation library reads documents from callers and from the browser host. Treat every one as untrusted. (The
tools read files of this repository, which a pull request reviews.)

- The size gate of `SpecValidator` is `ValidationOptions.MaxDocumentBytes` (`SuppliedSchema.MAX_BYTES` bounds a
  supplied schema text before it compiles, which is a different text). The gate is 0 (no limit) by default, because the
  specification names none, so a host that takes documents from strangers sets it. A new entry point checks it before
  it allocates or parses, as `Validate(Stream)` does by reading at most one byte past it.
- Every entry point runs `DocumentGate.Check` before any parse. It refuses repeated member names (a second wire form,
  `AGENTS.md` rule 3), text deeper than the limit and invalid UTF-8. A later parse of text that the gate passed keeps
  the gate's `MaxDepth`. Never parse untrusted text that has not passed the gate.
- Refuse malformed input with the specific finding or exception. Never guess, repair or skip it.
- A `Finding` caps its whole message (`Finding.MAX_MESSAGE_LENGTH`: the head, the whole length and the tail that holds
  the rule id), and every message relies on that bound, because a message quotes document values whole in many places
  and no message may grow with the document. New code that quotes an untrusted value also cuts it
  (`CatalogSchema.Quoted`: 64 UTF-16 code units and the length of the whole value; `TypeInterner.Describe` for a type
  expression), so that the rest of the message stays readable.

### 9. Types and data

- Immutable data is a `record` or a `readonly record struct`; a data carrier, a test scenario or a helper result
  never has public mutable fields. Seal classes that nothing derives from.
- Do not invent a helper, a "shared extractor" or an options object to avoid repeating three to ten lines
  (`AGENTS.md` rule 5). Duplicate the clear code in the caller; extract a type only when it carries behaviour and
  invariants that more than one caller needs.
- No configuration point on a serializer (`AGENTS.md` rule 2).

### 10. Tests

- Tests are TUnit: `[Test]`, `[Arguments]`, `[MethodDataSource]`, and its built-in assertions
  (`await Assert.That(actual).IsEqualTo(expected)`). No second assertion library; the package gate
  (`Scripts/BannedTerms.cs`) refuses banned ones.
- Package versions live in `Directory.Packages.props`; a `PackageReference` has no `Version`.
- Compare the contents of arrays and collections (`IsEquivalentTo`), not references. Do not assert a constant
  (`Assert.That(true).IsTrue()`); the assertion states the property being tested. A test that cannot fail is
  removed or fixed.
- A bug is fixed test first: write the failing test, see it fail for the stated reason, then fix. A rule of the
  spec is tested against its vectors in `vectors/` and `conformance/`, refusals included (`AGENTS.md` rule 3).
- A test never sleeps to wait for a race and never retries until it passes (`AGENTS.md`, NO HACKS). Use a signal,
  a task or a bounded wait on a condition that the code sets.
- Process or network resources a test starts are stopped by the test (`await using`, `finally`) and listed in the
  report (`AGENTS.md`, "Process hygiene"). Use an ephemeral port, never a hard-coded one.

### 11. Check the error arm first

Handle a failure before you read the success value: test the result or status first, return or throw, then use the
value. Do not read a payload and look for the error afterwards.

### 12. Before you say done

1. `dotnet csharpier format .` and `git status` shows only your files.
2. `dotnet build OpenTransport.slnx` has no warning.
3. `dotnet test` passes.
4. `dotnet Scripts/BannedTerms.cs` passes (the packages check needs no variable; the terms check needs the
   `OT_BANNED_TERMS` variable and never prints it).
5. For a `.md` file: `markdownlint` with the repo config exits 0.

Update this skill in the same change when a rule here and the build stop agreeing.

Rules change only on the owner's request: `AGENTS.md`, "Only the owner sets rules".
