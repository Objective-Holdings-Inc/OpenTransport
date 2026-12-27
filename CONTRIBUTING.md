# Contributing to OpenTransport

1. Read `AGENTS.md` (the binding contract), `CONTEXT.md` (vocabulary) and `DESIGN-LOCK.md`
   (decisions that change only with the owner's say-so).
2. Before your first commit in a clone: `git config user.email noreply@git.objective.holdings`
   (author and committer email must be that address; CI checks the whole history, so it also accepts
   `noreply@objective.holdings`, the address of the earlier commits, and `noreply@github.com` as a committer).
3. Build and test: `dotnet tool restore`, `dotnet csharpier check .`, `dotnet build`, `dotnet test`.
   `dotnet test` also runs the vector generator cross-checks (`tools/VectorGen.Tests`). They need JDK 20 or newer
   (`Float.floatToFloat16`; CI installs 21) with `javac` and `java` on the path, Node.js, and GCC with libquadmath
   (`gcc` on the path, or the program named by `VECTORGEN_GCC`; on macOS `gcc` is Apple clang, so install GCC). With an
   older JDK the cross-check fails at once and names the required version; it is never skipped.
   On macOS clone under the physical path (`/private/tmp/...`, not `/tmp`, which is a symlink): two spellings of one
   path race in `dotnet restore` (`project.assets.json already exists`).
4. Public API changes update `PublicAPI.Unshipped.txt` in the same change.
5. Behaviour that two languages must share starts as a change to the `OpenTransport` spec repo.
6. Reviews are done by maintainers and their review agents; there is no automated review bot.
   A change merges after CI is green and the review ledger approves it; findings are fixed in the
   change (`AGENTS.md`, "Findings are fixed, not deferred").
7. Licence: MIT. By contributing you agree your contribution is MIT-licensed.
8. No commercial or community-licensed test dependencies in any Objective-Holdings repo. The gate
   fails when any tracked file names a banned package (`FluentAssertions` and every id that starts
   with it): a project, props, targets or other MSBuild file (any tracked file whose first element is
   `Project`, whatever it is called), `packages.config` and `packages.<name>.config`, a lock file,
   a `.nuspec`, `global.json` (`msbuild-sdks`), `dotnet-tools.json`, a `#:package` or `#:sdk`
   directive, an `Sdk` attribute, a `DotNetCliToolReference`, a `Reference`, `Analyzer` or `ReferencePath` assembly name, and the
   `Known*Pack` and `KnownFrameworkReference` items. An id that MSBuild would evaluate (`$(X)`, `@(List)`, a wildcard outside a pack
   name pattern, an escape) is exit 2, because the gate cannot read the package it names. So is
   anything else that decides what a restore fetches or runs without being readable as an id:
   a property that moves the restore output or its sources (`BaseIntermediateOutputPath`,
   `RestoreOutputPath`, `RestoreSources`, `ProjectAssetsFile` and the like, in an MSBuild file, a
   response file or a `#:property` directive), a target that is not one this repository defines or that
   hooks anything but `Build`, `CoreCompile` or `ResolveLockFileAnalyzers`, `InitialTargets`,
   `TreatAsLocalProperty`, an SDK that is not in the allow list, the tasks `DownloadFile`, `Unzip` and
   `Exec`, `WriteLinesToFile`, a property that ends in `ToolExe` or `ToolPath`, a submodule, an `MSBuild` or `CallTarget` task that runs a target other than `Build` and
   `Publish` or sets a restore property, a `#:package` of a file-based app (restored outside the repository,
   where `restored` does not read its dependencies; a banned id is still a hit), an inline task, a task output that adds package items, a `nuget.config` with a source other
   than nuget.org, a tracked response file, a tracked binary (`.dll`, `.exe`, `.nupkg`, `.snupkg`) and a
   tracked symbolic link that points outside the repository. Add a name to an allow list in the script only when a project of this
   repository needs it.

   Check it locally, with no secret: `dotnet Scripts/BannedTerms.cs packages` (exit 0 clean, 1 hit with
   `file:line`, 2 error: a file that is not well-formed or is no text, or an id that is not literal).
   Right after `dotnet restore`, `dotnet Scripts/BannedTerms.cs restored` runs the same rule over every
   library of the restored graph (and the file names inside each library), transitive packages included
   (exit 2 when nothing was restored, when a tracked C#, F# or Visual Basic project has no assets file,
   and when an assets file is tracked). Prove the matchers and the exit codes with
   `dotnet Scripts/BannedTerms.cs self-test`, which also runs the script over temporary repositories.
   Run all three before a change is pushed.

   The gate defends against accidents and ordinary bad faith, not against a contributor who edits the
   gate itself: the script is reviewed like any code.
9. The banned-terms check needs the private pattern: `OT_BANNED_TERMS` is a regular expression, the
   repository variable `BANNED_TERMS` in CI. `dotnet Scripts/BannedTerms.cs` runs the package check
   and the terms scan, reports everything either finds, and exits 2 when the pattern is not set or is
   not a regular expression, a file could not be read, an id is not literal, a file does something the
   gate refuses, or the pattern did not finish on a line within 5 seconds, else 1 when anything was
   found. A file that is no text in the encodings the gate reads is scanned as Latin-1 and as UTF-16.
