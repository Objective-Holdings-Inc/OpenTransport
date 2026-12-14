# Contributing to OpenTransport

1. Read `AGENTS.md` (the binding contract), `CONTEXT.md` (vocabulary) and `DESIGN-LOCK.md`
   (decisions that change only with the owner's say-so).
2. Before your first commit in a clone: `git config user.email noreply@objective.holdings`
   (author and committer email must be that address; CI checks it).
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
   fails when any tracked project, props, targets, lock file or `#:package` directive references a
   banned package (`FluentAssertions` and every id that starts with it). Check it locally, with no
   secret: `dotnet Scripts/BannedTerms.cs packages` (exit 0 clean, 1 hit with `file:line`, 2 error, also for a project file that is not well-formed XML), and
   prove the matcher with `dotnet Scripts/BannedTerms.cs self-test`. CI runs both on every push.
9. The banned-terms check needs the private pattern: `OT_BANNED_TERMS` is a regular expression, the
   repository variable `BANNED_TERMS` in CI. `dotnet Scripts/BannedTerms.cs` runs the package check
   first, then the terms, and exits 2 when the pattern is not set.
