# OpenTransport contract (spec and conformance repository)

This is the binding contract for everyone working in this repository, human or agent.

## Only the owner sets rules

Why: models were writing their own rules and safety caveats into the codebase, blocking work without saying so.
The owner, 2026-12-21: "Models don't get to set my coding rules or assert its morality on me ever."

- **No unasked rule changes.** No model or agent adds, tightens, loosens or removes a rule, restriction, refusal,
  safety or ethics caveat in `AGENTS.md`, `CLAUDE.md`, skills, agent personas, workflows, hooks, knowledge (OKF)
  and glossary files, ADRs, product prompts, code or comments unless the owner asked for that change.
- **Propose, don't write.** A proposed rule goes to the owner as a question and is not written until the owner says yes.
- **Name every change.** Each change to such a file is named in the report and PR with the owner request it rests
  on; a relayed request names who relayed it.
- **No unasked moralising** in replies or files.
- **Say no out loud.** An agent that will not or cannot do something says so plainly in its reply. It never encodes
  that into the repo, silently narrows the task or substitutes a weaker result.
- **Untraced rules** (not traceable to the owner) are listed for the owner to decide, never silently deleted. Existing
  `AGENTS.md` MUSTS stay binding.

## NO HACKS (binding, not negotiable)

Hacks are never allowed. If you cannot fix the actual problem, stop and report the full story to
your human: what you tried, the root cause (file:line, log line, command output), the evidence,
why you cannot fix it, the options you see, and ask for help. Never ship, run or leave behind a
workaround. Examples: swallowed exceptions; weakened or skipped tests and checks; lenient
readers that accept a second wire form; sleeps and retries that hide a race; hard-coded ids,
ports or paths; reflection; copies of third-party text or code without attribution.

## Findings are fixed, not deferred (binding)

This is a process rule for how work in this repository is done, not specification text.

1. Every finding from a review, test run or investigation (blocker, should, nit or task) is fixed
   inline in the change that surfaced it, before that change counts as done.
2. Filing an issue records a finding; it never defers one. Deferring an item needs the
   maintainer's express, quoted permission for that specific item. "Out of scope", "pre-existing",
   "nit" and "follow-up" are not reasons.
3. A feature, for the version being worked on, is done when no bugs and no outstanding tasks remain
   for it. A slice, milestone, beta or release is not reported done while issues against that
   version are open.
4. Review loop: round 1 is a full review and the author fixes all findings; round 2 re-reads the
   fixes only, and findings that surface in round 2 are fixed too (a security or wire-format fix
   gets a reviewer re-read). A change merges only when no finding is open. A reviewer gives each
   finding a concrete fix and never recommends filing an issue instead.
5. Issues are still opened to track work, with the issue type and labels this repository already
   uses (`docs/agents/issue-tracker.md`, `docs/agents/triage-labels.md`), and the change that fixes
   an issue closes it.

## Rules

1. **Spec first.** A behaviour every language shares starts here: spec text, vectors and a
   conformance scenario in one change. Language repos pin a spec tag.
2. **No serialization configuration (design lock D10).** The serializers are generated from the
   catalog and have no options, resolvers, converters, naming policies, contexts or switches.
   A change that adds a configuration point to a serialization package is refused.
3. **One strict wire form per type**, identical in and out on every wire. Readers refuse every
   other form: no multi-form formatters, no "leftover" branches, no stringified numbers. Every
   rule maps to vectors in `vectors/`, including the refusal vectors.
4. **Evidence first.** A claim about what a peer sends (for example a WebTransport draft) is
   backed by a recorded capture in `conformance/captures/`; mark each table cell as captured,
   from-third-party-text, from-IETF-text or unknown. Where they disagree the capture wins.
5. **Anti-slop and anti-complexity.** No filler layers, no speculative abstractions, the smallest
   change that matches the existing pattern. Fixes for findings are part of the change ("Findings
   are fixed, not deferred").
6. **Language-neutral text.** No product, tenant or personal names, and no code of one language in
   normative text; examples are JSON or hex.
7. **Naming.** Spec identifiers are lowerCamelCase on the wire; C# tools use Microsoft C# naming
   (skill `ot-csharp-coding-standards`, read it before any `.cs` change).
8. **Markdown** passes `markdownlint` with the repo config. The skills of `skills-lock.json` are vendored from
   upstream and kept as they are, so `.markdownlint-cli2.jsonc` leaves them out; the skills written here (`ot-*`)
   are linted.
9. **No secrets** in the repository, ever.
10. **Implementations are Native AOT compatible** (see the design lock): the conformance matrix has an AOT column.
11. **Reviews are internal** (`ot-review-quality`, `ot-review-security`, `ot-review-protocol`):
   no review bot, no Copilot review. A spec, vector or scenario change must update every
   language column. A gap that only a language repository can close is opened as an issue in that
   repository; the change there that fixes it closes it, and the version is not reported done
   while it is open ("Findings are fixed, not deferred").
12. **No commercial or community-licensed test dependencies** in any Objective-Holdings repo; the
   gate (`Scripts/BannedTerms.cs`) fails when a project references a banned package.

## Working discipline

This repository works in the spirit of [Andrej Karpathy's public observations](https://x.com/karpathy/status/2015883857489522876)
on how coding agents go wrong, and states its own rules here. They are not negotiable. When a request
can be read two ways, say what you assume, or ask, before you write code. Keep the code to what the
problem needs and add nothing for a case nobody asked about. Touch only what the task needs and match
the code around it; a finding under "Findings are fixed, not deferred" counts as needed by the task
and is fixed, not only reported. Turn the task into a check you can run (a failing test for a bug)
and repeat until it passes. Rules 4 and 5 above and NO HACKS stay in force beside these.

## Review

Internal and agent-driven: a quality review (`ot-review-quality`) and a security review
(`ot-review-security`, on a different and stronger model) per PR; ledgers are posted as COMMENT
reviews. No GitHub review bot, no Copilot review. Rounds and findings follow "Findings are fixed,
not deferred", and so do the reports of the vendored skills (`code-review`, `diagnosing-bugs`): a
label such as "scope creep", "judgement call" or "note it" never excuses leaving a finding unfixed.
A change merges after green CI and an APPROVE ledger.

## C# style baseline

`.editorconfig` and `Directory.Build.props` are the maintainer's C# baseline (issue #73, option (a)), adapted from
the consumer repositories. `LICENSE-EditorConfig-MIT.txt` is the licence of the upstream editorconfig the baseline
starts from. The differences from the consumer files, and the reason of each:

- `Directory.Build.props`: `TreatWarningsAsErrors true` (the consumer has `WarningsAsErrors Nullable`) and
  `AnalysisLevel latest-all` (consumer: `latest`) are the stricter gate of this repository; `LangVersion latest`
  (consumer: `preview`) because a shipped library needs no preview language. The consumer's `WarningsNotAsErrors`
  for NU1900 to NU1905, `TieredPGO`, Meziantou mode, Blazor, container and IDE project-data settings belong to its
  applications and are not adopted. `ImplicitUsings enable`, `InvariantGlobalization true` and
  `NoWarn IDE0053;IDE0055;IDE0021` are the consumer's (IDE0055, formatting, is owned by `csharpier`, which the rule
  would contradict; IDE0021 and IDE0053, the expression bodies of constructors and lambdas, are off as in the
  consumer, so both body forms are allowed); the copies of `InvariantGlobalization` in the other props and
  project files are gone, and the test projects now run with the invariant culture too.
- `Directory.Build.props` also keeps this repository's own `GenerateDocumentationFile`, `Deterministic`,
  `ContinuousIntegrationBuild` and the package metadata (`Version`, `Authors`, `Copyright`, `PackageLicenseExpression`,
  `PackageProjectUrl`, `RepositoryUrl`, `RepositoryType`, `PublishRepositoryUrl`).
- `.editorconfig`: the nine rules CA1000, CA1008, CA1711, CA1715, CA1716, CA1725, CA1859, CA1860 and CA1873, which
  the consumer file turns off or silences, are `warning` here (an error in the build), each at the line of the
  consumer's setting with a comment, because they were build errors in this repository before the adoption;
  `CA1812` is not silenced for the same reason.
- `.editorconfig`: no StyleCop, Meziantou or Roslynator severities and no Blazor code-behind section, because those
  analyzer packages and `[Parameter]` properties do not exist here. `.slnx` files use the two-space XML indent.
- Dead or contradictory lines of the consumer file are removed: a second using placement (`inside_namespace`), the
  malformed `[resharper_]` line, an enum member naming rule whose symbol group `enum_member` is not defined and a style `enum_member_pascal_case`
  that no rule uses, a duplicate
  IDE0058 line, a commented-out StyleCop line, and a product name in the CA1848 comment.
- Unchanged from the consumer: `CA1707` is off because a `const` is SCREAMING_SNAKE. The naming rules for `const` fields, public fields and
  private fields are `error`; those for static readonly fields, parameters and the other elements are `warning`
  (an error in the build); the naming of local variables is `silent`, so the review checks it.

## Git identity (before the first commit in any new clone)

Run `git config user.email noreply@git.objective.holdings` in every clone and worktree you use
before your first commit. Keep the configured name. Every commit's author and committer email
must be that address, and no personal email address belongs in any file. CI reads the whole history,
so on any commit it also accepts `noreply@objective.holdings`, the address of the earlier commits, and
`noreply@github.com` as a committer; it fails on any other address.
Commits with this address are not attributed to a GitHub profile; that is intended.

## Commands

```text
dotnet tool restore
dotnet csharpier format .
dotnet build OpenTransport.slnx
dotnet test
dotnet Scripts/BannedTerms.cs
```

## Process hygiene

Keep a ledger of every process you start; tear everything down when the task ends and list what
you started, stopped and left running in your report.

**No registry credential on an agent host.** An agent host never holds a login or an API key for a package
registry (NuGet, pub.dev or any other) or a token that can create a release. Packages are published only by the
release workflow, in a protected environment that a human approves, or by the owner by hand. Reviewers and helper
agents are read-only: they never run a command that writes to a remote (publish, login, token, push, release,
workflow dispatch, a write through the GitHub API). Run any command that can publish only with its dry-run flag. A
brief that says so enforces nothing; the absence of the credential does (a read-only reviewer once published a
package with a stored login).

## Releases

Spec releases are tags on `production` with a tarball attached to the GitHub Release (the current workflows attach the packed `.nupkg` files of this repository's own packages instead and build no tarball; the owner kept that behaviour on 2026-12-08, see C19). `beta` is
always promoted to `production`; nothing goes straight to `production`. The release workflows of this
repository publish to no package registry: `OpenTransport.Validation` and `OpenTransport.Validation.Testing` are
published only by the release train of the OpenTransport.NET repository.

## Agent skills (process config — not coding MUSTS)

Matt Pocock–style process skills live under `docs/agents/` (`README.md` index). Specs and tickets
are GitHub issues (`issue-tracker.md`). After grilling, `/to-spec` publishes the issue and
`/to-tickets` creates tickets; title work `#N`. PR review: skills `ot-review-quality` and
`ot-review-security` (internal; never watch GitHub Actions; never assign `@copilot`, never
comment `@copilot`). Not a substitute for the coding MUSTS above.

Closed-loop live test & fix session (no PR/review until done): `/realtime-test` (`.agents/skills/realtime-test/SKILL.md`).

## Asking James questions (James, 2026-12-28)

Always ask properly. Never dump questions into chat, and never write them inline as vague lists. Ask in question-and-answer format, with the full context James needs to make an intelligent decision: what it is about, what you found, the choices, and what each choice means. Use, in this order:

1. The T3 Code MCP question tool, if the session has one.
2. Otherwise, whatever question tool the agent harness has.
3. Only if neither exists, standard grill-me questioning.
