---
lockVersion: 4
date: 2026-11-30
owner: James Hancock
built: false
---

# OpenTransport design lock

Decisions here change only with the owner's say-so. A change needs `lockVersion + 1`, a new
change record with the owner's quoted instruction, and the guard tests kept. `built: false`
means no guard exists yet; each guard is the test the implementation must create with exactly
that name.

## Locked decisions

### D1. WebTransport first, WebSocket fallback, REST projection

- Decision: native WebTransport is used everywhere it is available, WebSockets are the fallback, and every non-duplex operation is also exposed as REST (a hub is a root path, its operations are sub paths, non-hub operations are literals).
- Owner words: "Native WebTransport everywhere, fall back to WebSockets, REST exposure (hub = root path, operations = sub paths; non-hubs are literals)" (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `conformance/scenarios/transport-selection.json::fallback`
- Status: LOCKED

### D2. Server generation emits two documents

- Decision: server generation emits the OpenTransportApi catalog and an OpenAPI 3.2 document with full generics, both at build time from one model.
- Owner words: "server generation emits OpenTransportApi doc + OpenAPI 3.2 with full generics" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `conformance/scenarios/openapi-generics.json::expanded-and-template`
- Status: LOCKED

### D3. Speak the peer's WebTransport draft

- Decision: a server identifies the draft the peer speaks (SETTINGS codepoints, the draft header, the CONNECT protocol token) and speaks that draft, supporting several at once: at least draft-02 (Chrome, Firefox), the Safari line (07 and 13) and the current IETF revision (17 and later). A client sends every codepoint it supports. The capability table lives in `spec/draft-matrix.md` with a test per draft.
- Owner words: "speak the revision the browser supports and what Dart and other clients support, so everything is cleaned up. If there is a way to identify the draft the peer is sending ... identify it and speak THAT draft" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `conformance/scenarios/draft-negotiation.json::each-draft`
- Status: LOCKED

### D4. One strict wire form

- Decision: every type has exactly one wire form on every wire; readers refuse every other form; numbers are numeric, enums are integers, decimals and GUIDs and dates use the forms in `spec/protocol.md` section 4.
- Owner words: "every type has exactly one strict wire form, the same in and out, on every wire ... readers refuse every other form" (James Hancock, 2026-11-15)
- Date: 2026-11-15
- Ports: none
- Guard: `vectors/wire.json::refusal-vectors`
- Status: LOCKED

### D5. Releases from beta and production, published automatically, gated on secrets

- Decision: `main` never publishes; `beta` publishes beta versions; `production` is only promoted from a beta commit; publishing runs only when the registry secret exists.
- Owner words: "release automation from branches Beta and Production (Beta always promoted to Production) and AUTOMATIC publishing to NuGet, pub.dev, etc." (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `.github/workflows/release-production.yml::requires-beta-tag`
- Status: LOCKED

### D6. CI yes, automated PR review no

- Decision: GitHub Actions build, test, benchmark and release; pull-request review stays internal and agent-driven.
- Owner words: "CI (GitHub Actions) YES for build, test, benchmarks, release but NOT for PR review" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `.github/workflows/ci.yml::no-review-bot`
- Status: LOCKED

### D7. Record hubs are in scope

- Decision: the abstract record with a Guid id and bidirectional streamed updates is part of the surface every language supports.
- Owner words: "the abstract Guid-Id record with bidirectional streamed updates (ticket #249/#1187)" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `conformance/scenarios/record-hub.json::open-update-delete`
- Status: LOCKED

### D8. MIT licence

- Decision: every repository is MIT licensed.
- Owner words: "MIT licence" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `LICENSE::MIT`
- Status: LOCKED

### D9. Fully Native AOT compatible, usable as a library

- Decision: every library is fully Native AOT and trimming compatible (AOT and trim analyzers on, an AOT publish test in CI, no reflection-only paths: source generators instead; native calls use source-generated `LibraryImport` or function pointers) and is usable as a library built into other projects with extension-method setup, like YARP.
- Owner words: "every Open* library must be FULLY NATIVE-AOT compatible (trimming/AOT analyzers on, AOT publish test in CI, no reflection-only paths: source generators instead) and must be usable as a LIBRARY built into other projects" (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `tests/AotSmoke::PublishAotAndRun`
- Status: LOCKED

### D10. Hard-coded serialization: no configuration points

- Decision: the OpenTransport serializers (MessagePack, JSON and the Dart codecs) are generated at build time from the catalog and contract types and have no user-visible options, resolvers, converters, naming policies, contexts, switches or attributes that can alter a wire form. Client and server cannot disagree because nothing is configurable; mismatches are refused at negotiation. Types that cross the wire are OpenTransport contract types. One slot table in the catalog drives the C# serializers, the Dart codecs, REST bodies and OpenAPI 3.2 schemas, and one golden-plus-refusal conformance suite proves every language byte-identical. Readers refuse every other form (no leniency, no case-insensitivity, no aliases).
- Owner words: "We want hard coded always consistent serialization and deserialization. No flexibility in how it's done on client or server. So we need these libraries to force it to our standard." (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `conformance/scenarios/serialization.json::no-configuration-points`; a local drift guard script `Scripts/DriftGuard.cs::NoSerializationOptions`
- Status: LOCKED

### D11. IEEE 754 decimals and the full IEEE type set

- Decision: the money and decimal slot is IEEE 754-2008 decimal, with Decimal128 as the general decimal and Decimal32 and Decimal64 also fully supported as their own slot kinds, in every language. The slot table covers the full IEEE 754 set: binary16, binary32, binary64 and binary128 floats, decimal32, decimal64 and decimal128, signed and unsigned integers from 8 to 128 bits, plus bool, string, bytes, GUID, dates, times and duration. Every language provides a native type per slot, or a typed wrapper over the raw IEEE bits where it has none. Storage systems convert at their own boundary.
- Owner words: "No. Use Decimal128, support all of the DecimalXX for ieee standards. You'll have to convert for RavenDb." and "make sure you have a good solid surface area for all major languages of data types fully supported on IEEE standards." (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `vectors/decimal.json::golden-and-refusal`; `vectors/ieee.json::golden-and-refusal`
- Status: LOCKED

### D12. JSON: only text and dates are text; every other kind is a real number

- Decision: in JSON only strings and dates and times are text. Every other numeric kind is a real JSON number with one canonical text: integers of every width (including 64 and 128 bit), floats, enums as integers, and the IEEE decimals as exact decimal number literals. Readers in double-based environments must use a lossless number parser. GUIDs and base64 bytes have no numeric form and stay text.
- Owner words: "No text things except for text and dates/times. Everything else goes as real numbers." (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `vectors/json-numbers.json::golden-and-refusal`
- Status: LOCKED

### D13. No wire profiles

- Decision: there is no wire-profile extension point; each adopter migrates to the packages in one cut.
- Owner words: "Q2 drop the profile: YES (single #815 cut)." (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `Scripts/DriftGuard.cs::NoSerializationOptions`
- Status: LOCKED

## Change records

### C1. Initial lock

- Date: 2026-11-30
- Owner instruction: the 2026-11-30 rulings relayed by the Orchestrator (see each decision's owner words).
- Evidence: none (pre-build)

### C2. Native AOT

- Date: 2026-11-30
- Owner instruction: "every Open* library must be FULLY NATIVE-AOT compatible ... and must be usable as a LIBRARY built into other projects, just like YARP" (relayed by the Orchestrator, 2026-11-30)
- Evidence: none (pre-build)

### C3. Hard-coded serialization

- Date: 2026-11-30
- Owner instruction: "We want hard coded always consistent serialization and deserialization. No flexibility in how it's done on client or server. So we need these libraries to force it to our standard." (relayed by the Orchestrator, 2026-11-30)
- Evidence: none (pre-build)

### C4. IEEE decimals, JSON numbers, no profiles

- Date: 2026-11-30
- Owner instruction: the three quotations under D11, D12 and D13 (relayed by the Orchestrator, 2026-11-30).
- Evidence: none (pre-build)
