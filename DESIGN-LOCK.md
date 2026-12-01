---
lockVersion: 10
date: 2026-12-01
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

### D14. Numeric rules: no NaN or infinity, negative zero, duration, canonical texts, ext codes

- Decision: no float or decimal slot carries NaN or infinity on any wire. Decimals fold negative zero to positive zero on write and refuse it on read; binary floats carry negative zero. The nine `double` money and rate fields in the first adopter move to Decimal128 in the same cut. `duration` is a kind: an int64 count of microseconds, a JSON number. The decimal JSON text is the to-scientific-string form. Decimals and the wider kinds use MessagePack ext codes 0x12 decimal128, 0x13 decimal64, 0x14 decimal32, 0x15 int128, 0x16 uint128, 0x17 binary128, 0x18 binary16 (GUID stays 0x11; 0x10 is retired and never reused). A storage system that cannot hold the full range refuses the value at its own boundary and names it. The hello carries only the catalog version, and minor versions may only add. GUIDs (lowercase canonical text) and bytes (padded base64) stay text in JSON.
- Owner words: "Nan: Agreed. We don't support it." and "Agreed" (restricted storage range, refusal at save) and "Ok" (negative zero) and "Yes" (nine double money fields, duration kind, decimal JSON text, hello and catalog evolution) and "yes" (GUIDs and bytes stay text in JSON); the ext codes were proposed in the design and accepted in the owner's summary. (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `vectors/ieee.json::refuse-nan-infinity`; `vectors/decimal.json::negative-zero`; `vectors/json-numbers.json::decimal-text`
- Status: LOCKED

### D15. Dart targets native and dart2wasm

- Decision: the Dart package targets native and dart2wasm. Release builds of the owner's apps compile to WebAssembly and get exact 64-bit and wider behaviour; debug builds do not, and a debug dart2js path, if any, is not a correctness target: it refuses the 64-bit and wider kinds at start-up with a clear error.
- Owner words: "all apps compile to wasm, just debug not. Functionally not an issue, but for correctness production will get you the real deal." (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `vectors/ieee.json::dart-wasm-and-native-runner`
- Status: LOCKED

### D16. Perfect or refused: JSON whitespace and `json` key order

- Decision: a JSON reader refuses whitespace outside strings (one text per value); users do not choose the JSON or MessagePack structure; a client that goes off the reservation is refused. Object keys inside a `json` value are sorted by their UTF-8 bytes, exactly like a `map`.
- Owner words: "Yes. We're hard coding best of breed, users don't get to choose json or messagepack structure. It's perfect or refused. Our clients do perfect, so the only time they'd have issues is if they go off the reservation." (JSON whitespace) and "Yes." (key order of a `json` value) (relayed by the Orchestrator, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `vectors/json-numbers.json::refuse-whitespace`; `vectors/objects.json::json-value-key-order`
- Status: LOCKED

### D17. Member order of contract types on the wire

- Decision: members of an object are written, and readers enforce them, in this one total order: (1) by inheritance level, base-class members before derived-class members (a stacked numbering, so no two members of a hierarchy overlap: the root's members are 1, 2, 3, 4 and a child's are 1-1, 1-2, 1-3; the sort key is the path of level, order, name); (2) within a level, members with an explicit `[DataMember(Order = n)]` come first, ascending by `n`; (3) then members without `Order`, ascending by member name as ordinal UTF-8 bytes. Two members with the same `Order` in one level are a generator error; `Order` on some members only is allowed; a member name may not repeat anywhere in a hierarchy. A change in a type's order is a breaking change caught by the catalog drift guard.
- Owner words: "Unless DataMember has an index attribute, then use that, and any that don't have index, order byte. And with inheritence you'll have to create stacked numbering based on the inheritence so that there aren't any overlaps. I.e. root gets 1,2,3,4 and child would get something like 1-1, 1-2, 1-3 etc. or something that works." (relayed by the Orchestrator, 2026-12-01)
- Date: 2026-12-01
- Ports: none
- Guard: `vectors/objects.json::member-order`; `tools/SlotsCheck.Tests::MemberOrderRulesAreSpecified`
- Status: LOCKED

### D18. The first adopter's Dart code may adopt the OpenTransport forms before its single cut

- Decision: the first adopter's Dart code may adopt the OpenTransport package and do the type sweep before that adopter's single wire cut (#815), despite its interim freeze on Dart date fields, through an ADR 0056 amendment. This is the explicit exception that allows the Dart regeneration of the date, time and duration properties ahead of the cut: Dart properties convert to the form the server writes TODAY on the OpenTransport MessagePack path (`DateOnly` and `TimeOnly` as integers, `TimeSpan` members as microsecond integers), which is NOT the strict OpenTransport 1.0 form (`DateOnly` is `yyyy-MM-dd` text and `TimeOnly` is `HH:mm:ss.ffffff` text, OT-WIRE-412 to 414); the strict form arrives with the cut. It adds no second form: the readers take the one form of their path and refuse every other.
- Owner words: the owner approved the design defaults on 2026-11-30, including "Dart may adopt before #815 via an ADR 0056 amendment" (relayed by the Orchestrator, 2026-11-30; the question was "may Dart adopt the public package and do the type sweep before #815 despite the interim freeze on Dart date fields", answered yes, as an ADR 0056 amendment).
- Date: 2026-11-30
- Ports: ADR 0056 amendment 1 (draft in the adopter's planning notes)
- Guard: `vectors/ieee.json::refuse-second-form`
- Status: LOCKED

### D19. MessagePack objects are positional arrays, unions are `[case rank, members]`

- Decision: a MessagePack object is an `array` of exactly N items, one per member, in the D17 order; the position is the rank of the member under the D17 sort key (level, then members with `Order` ascending, then the rest by ordinal UTF-8 name), `Order` is a sort key and not an index (OT-WIRE-523, 524), there are no holes and no names, and a null member is `c0`. A union is an `array` of an integer tag, the rank of the case id by UTF-8 bytes, followed by that case's members (OT-WIRE-530, 531). A `json` tree is a MessagePack value tree of the same strictness (OT-WIRE-540, 541). The JSON form stays a name-keyed object in the same member order. A minor catalog version adds types, operations and hubs only, never members, so positions are a stable contract; they are pinned by the last released catalog and the drift guard (OT-WIRE-528). A partial record-hub update is its own patch type, never a partly filled record. The change of JSON key order for REST bodies belongs to the single cut that moves every wire to its strict form.
- Owner words: the owner answered yes to questions O1 to O5 of `messagepack-layout.md`, each as recommended, and approved P15 (relayed by the Orchestrator, 2026-12-01 07:50 EST; the relay gives the answers, not a sentence to quote).
- Date: 2026-12-01
- Ports: `OpenTransport.NET` and `OpenTransport.Dart` S1c and S4c implement it; the design document is `messagepack-layout.md` in the planning notes
- Guard: `vectors/objects.json` (every MessagePack object, union and `json` vector active, none `pending-owner`); `tools/SlotsCheck.Tests::NoVectorIsPendingOwnerForP15`
- Status: LOCKED

### D20. A client generated from the spec holds a uuid as its language's strong type, never as a string

- Decision: the wire stays the strict lowercase canonical text on JSON, in URL paths and in query strings, and ext `0x11` on MessagePack (OT-WIRE-404, 405). Every client or generator built from the catalog, the slot table or an OpenAPI document holds a `uuid` as the strong type of its language (the `languages` column of `spec/slots.json`: C# `System.Guid`, Dart a 16-byte value type or `package:uuid` `UuidValue`, Java `java.util.UUID`, Rust a `Uuid` wrapper, TypeScript a `Uuid` wrapper) and parses it at the boundary under OT-WIRE-405, refusing every other spelling (`non-canonical-text`). A string-typed `uuid` member, parameter or list element in generated code is a generator defect (OT-WIRE-407).
- Owner words: "It's non-optional. String over the wire but strong types in every client that can represent them." and "it also means that C# gets Guids, of course, not strings, on clients that are generated from the spec file." (relayed by the Orchestrator, 2026-12-01; owner words as relayed)
- Date: 2026-12-01
- Ports: `OpenTransport.NET`, `OpenTransport.Dart` and the adopters' generators
- Guard: `tools/SlotsCheck.Tests::EveryLanguageHoldsAUuidAsAStrongType`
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

### C5. Numeric rules and Dart targets

- Date: 2026-11-30
- Owner instruction: the answers quoted under D14 and D15 (relayed by the Orchestrator, 2026-11-30).
- Evidence: none (pre-build)

### C6. Perfect or refused, member order

- Date: 2026-12-01
- Owner instruction: the answers quoted under D16 and D17 (relayed by the Orchestrator, 2026-12-01).
- Evidence: none (pre-build)

### C7. Dart adoption before the cut

- Date: 2026-11-30
- Owner instruction: the approval quoted under D18 (relayed by the Orchestrator, 2026-11-30).
- Evidence: none (pre-build)

### C8. D18 clarified

- Date: 2026-12-01
- Change: D18 says the exception covers the form the server writes today (integers), not the strict 1.0 form (text); found by the .NET implementer because the earlier wording contradicted OT-WIRE-412 to 414 and the vectors.
- Evidence: `OpenTransport.NET` `docs/design/open-points.md` S1b.

### C9. MessagePack layout of objects and unions

- Date: 2026-12-01
- Owner instruction: the answers quoted under D19 (O1 to O5 yes, P15 approved; relayed by the Orchestrator, 2026-12-01).
- Change: P15 and O1 to O5 resolved; the 47 object, union and generic vectors that carried `pending-owner` in the file are active decided vectors, and with the 15 unmarked MessagePack refusals of objects, unions and `json` trees the runners held back, 62 cases are now run on the MessagePack side; the `layout-pending-owner` markers leave `spec/protocol.md`.
- Evidence: `vectors/objects.json`, `vectors/manifest.json`.

### C10. A generated client holds a uuid as a strong type

- Date: 2026-12-01
- Owner instruction: the two sentences quoted under D20 (relayed by the Orchestrator, 2026-12-01).
- Change: new decision D20 and rule OT-WIRE-407; the wire form of `uuid` is unchanged, so no vector changes. `tools/SlotsCheck` refuses a `uuid` language column whose type is a string type.
- Evidence: `spec/slots.json` (`uuid` languages), `tools/SlotsCheck.Tests::EveryLanguageHoldsAUuidAsAStrongType`.
