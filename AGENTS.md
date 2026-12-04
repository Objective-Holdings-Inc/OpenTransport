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

## Releases

Spec releases are tags on `production` with a tarball attached to the GitHub Release. `beta` is
always promoted to `production`; nothing goes straight to `production`.

## Agent skills (process config — not coding MUSTS)

Matt Pocock–style process skills live under `docs/agents/` (`README.md` index). Specs and tickets
are GitHub issues (`issue-tracker.md`). After grilling, `/to-spec` publishes the issue and
`/to-tickets` creates tickets; title work `#N`. PR review: skills `ot-review-quality` and
`ot-review-security` (internal; never watch GitHub Actions; never assign `@copilot`, never
comment `@copilot`). Not a substitute for the coding MUSTS above.
