# OpenTransport contract (spec and conformance repository)

This is the binding contract for everyone working in this repository, human or agent.

## NO HACKS (binding, not negotiable)

Hacks are never allowed. If you cannot fix the actual problem, stop and report the full story to
your human: what you tried, the root cause (file:line, log line, command output), the evidence,
why you cannot fix it, the options you see, and ask for help. Never ship, run or leave behind a
workaround. Examples: swallowed exceptions; weakened or skipped tests and checks; lenient
readers that accept a second wire form; sleeps and retries that hide a race; hard-coded ids,
ports or paths; reflection; copies of third-party text or code without attribution.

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
   change that matches the existing pattern.
6. **Language-neutral text.** No product, tenant or personal names, and no code of one language in
   normative text; examples are JSON or hex.
7. **Naming.** Spec identifiers are lowerCamelCase on the wire; C# tools use Microsoft C# naming.
8. **Markdown** passes `markdownlint` with the repo config.
9. **No secrets** in the repository, ever.
10. **Implementations are Native AOT compatible** (see the design lock): the conformance matrix has an AOT column.
11. **Reviews are internal** (`ot-review-quality`, `ot-review-security`, `ot-review-protocol`):
   no review bot, no Copilot review. A spec, vector or scenario change must update every
   language column or file the gap as an issue.
12. **No commercial or community-licensed test dependencies** in any Objective-Holdings repo; the
   gate (`Scripts/BannedTerms.cs`) fails when a project references a banned package.

## Working discipline

This repository works in the spirit of [Andrej Karpathy's public observations](https://x.com/karpathy/status/2015883857489522876)
on how coding agents go wrong, and states its own rules here. They are not negotiable. When a request
can be read two ways, say what you assume, or ask, before you write code. Keep the code to what the
problem needs and add nothing for a case nobody asked about. Touch only what the task needs and match
the code around it; report unrelated problems instead of fixing them. Turn the task into a check you
can run (a failing test for a bug) and repeat until it passes. Rules 4 and 5 above and NO HACKS stay in
force beside these.

## Review

Internal and agent-driven: a quality review (`ot-review-quality`) and a security review
(`ot-review-security`, on a different and stronger model) per PR; ledgers are posted as COMMENT
reviews. No GitHub review bot, no Copilot review. Round 1 is a full review, round 2 re-checks the
fixes, after that only blockers hold a merge and everything else becomes an issue. A change merges
after green CI and an APPROVE ledger.

## Git identity (before the first commit in any new clone)

Run `git config user.email noreply@objective.holdings` in every clone and worktree you use
before your first commit. Keep the configured name. Every commit's author and committer email
must be that address; CI fails otherwise, and no personal email address belongs in any file.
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
