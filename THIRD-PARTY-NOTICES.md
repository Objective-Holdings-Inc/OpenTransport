# Third-party notices

The packages of this repository carry `src/THIRD-PARTY-NOTICES.md`; this file lists the third-party material that is in
the repository but in no package.

## Vendored process skills (`.agents/skills`)

- Project: <https://github.com/mattpocock/skills>
- Licence: MIT
- Copyright: Copyright (c) 2026 Matt Pocock
- Base: commit `abeeaf95660ba9e8b7c753eb38f441ca707a8823` (recorded per skill in `skills-lock.json`).

These 24 skills are copies of the upstream files, byte for byte (checked against the git tree of that commit):
`ask-matt`, `code-review`, `codebase-design`, `diagnosing-bugs`, `domain-modeling`, `grill-me`, `grill-with-docs`, `grilling`, `handoff`, `implement`, `improve-codebase-architecture`, `prototype`, `research`, `setup-matt-pocock-skills`, `tdd`, `teach`, `to-questionnaire`, `to-spec`, `to-tickets`, `triage`, `wait-what`, `wayfinder`, `wizard`, `writing-for-agents`.
They are not part of the Software under the Objective Holdings Source-Available License (`LICENSE.md`, Section 11), carry
no header of ours, and stay under the MIT License below. The other skills in the folder
(`ot-csharp-coding-standards`, `ot-review-quality`, `ot-review-security`) were written by Objective Holdings Inc. and are under `LICENSE.md`.

The licence text of the upstream project, as published in its repository:

```text
MIT License

Copyright (c) 2026 Matt Pocock

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## AG-UI 1.0 fixtures (`vectors/agui-wire-vectors.json`)

- Project: <https://github.com/ag-ui-protocol/ag-ui>
- Licence: MIT
- Copyright: Copyright (c) 2025
- Base: commit `3cd41f922185583e56930bae48e1f56b68e21747` (`spec/1.0/fixtures/**/valid/*.json`, 135 valid fixtures).

The `aguiJson` values of the 135 `golden` cases in `vectors/agui-wire-vectors.json` are copied from the upstream
AG-UI 1.0 specification fixtures (paired with their canonical OpenTransport `json` text and MessagePack bytes).
They are a Third-Party Component: not part of the Specification under `SPEC-LICENSE.md` or of the Software under
`LICENSE.md`, and stay under the MIT License below.

The licence text of the upstream project, as published in its repository:

```text
MIT License

Copyright (c) 2025

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
