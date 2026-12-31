---
lockVersion: 20
date: 2026-12-31
owner: the repository owner
built: false
---

# OpenTransport design lock

Decisions here change only with the owner's say-so. A change needs `lockVersion + 1`, a new
change record with the owner's quoted instruction, and the guard tests kept. The bump of C16 was made
once, at publication, for every change accepted since lockVersion 12 (14 is the same kind of single bump, and
C20 is the single bump to 15). `built: false`
means no guard exists yet; each guard is the test the implementation must create with exactly
that name.

## Locked decisions

### D1. WebTransport first, WebSocket fallback, REST projection

- Decision: native WebTransport is used everywhere it is available, WebSockets are the fallback, and every non-duplex operation outside a hub is also exposed as REST (a hub is a root path, its operations are sub paths, non-hub operations are literals). A non-duplex client-initiated operation of a hub (a `unary`, a `server-stream` or a `client-stream`; `client-stream` and the omission from the OpenAPI document: owner-acknowledged 2026-12-08, C17) may be served on the session pair only and then has no REST route and is not in the OpenAPI document; a `duplex` and a `push` are never REST. (Amended 2026-12-07; the earlier text exposed every non-duplex operation, a hub's included, as REST.)
- Owner words: "Native WebTransport everywhere, fall back to WebSockets, REST exposure (hub = root path, operations = sub paths; non-hubs are literals)" (relayed by the Orchestrator, 2026-11-30) and "Owner decision (2026-12-07): item 12, session-only hub operations": catalog 1.0 admits session-only unary and server-stream operations on a hub, so that a hub operation of those shapes can move without being exposed as REST and push channels stay on OpenTransport (relayed by the Orchestrator; the relay gives the decision, not a sentence to quote beyond its name).
- Date: 2026-11-30
- Ports: none
- Guard: `conformance/scenarios/transport-selection.json::fallback`; `conformance/scenarios/hubs.json::hub-session-only-unary`; `conformance/scenarios/hubs.json::hub-session-only-server-stream`; `conformance/scenarios/rest.json::rest-session-only-hub-operation`; `conformance/catalog/refusals.json` (`invalid-transports.*`)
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
- Owner words: "every type has exactly one strict wire form, the same in and out, on every wire ... readers refuse every other form" (the owner, 2026-11-15)
- Date: 2026-11-15
- Ports: none
- Guard: `tools/SlotsCheck.Tests::TheManifestHoldsTheGuardGroupOfTheDesignLockAndTheFileRefusesEveryKind` (the group `refusal-vectors` of `wire.json`, and a refusal case for every kind it holds)
- Status: LOCKED

### D5. Releases from beta and production, published automatically after an approval

- Decision: `main` never publishes; `beta` publishes beta versions; `production` is only promoted from a beta commit; a publish to a package registry starts only after a human approves it in a protected environment, and uses the registry's trusted publishing (no stored credential on any agent host). (Amended 2026-12-08, C19: the first text said "publishing runs only when the registry secret exists" and each repository published its own packages; the NuGet packages of all five repositories are now published in lockstep by one release train in OpenTransport.NET, the Dart packages by the release workflow of OpenTransport.Dart, and the spec repository only tags and attaches its own packed files.)
- Owner words: "release automation from branches Beta and Production (Beta always promoted to Production) and AUTOMATIC publishing to NuGet, pub.dev, etc." (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `tools/SlotsCheck.Tests::ProductionIsPromotedOnlyFromABetaCommit` (`tools/SlotsCheck.Tests::EveryWorkflowIsExactlyTheOneTheDesignLockGuards` pins `.github/workflows/release-production.yml` exactly: the gate step that fails the job unless HEAD carries a `vX.Y.Z-beta.N` tag, before the step that tags)
- Status: LOCKED

### D6. CI yes, automated PR review no

- Decision: GitHub Actions build, test, benchmark and release; pull-request review stays internal and agent-driven.
- Owner words: "CI (GitHub Actions) YES for build, test, benchmarks, release but NOT for PR review" (relayed, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `tools/SlotsCheck.Tests::EveryWorkflowIsExactlyTheOneTheDesignLockGuards`; `tools/SlotsCheck.Tests::TheFilesOfDotGithubAreTheOnesTheDesignLockGuards` (read the four files of `.github/workflows`, each pinned byte for byte: no review step, action, permission or event can be added without changing the pin)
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
- Guard: `tools/SlotsCheck.Tests::TheManifestHoldsTheGuardGroupOfTheDesignLockAndTheFileRefusesEveryKind` (the group `golden-and-refusal` of `decimal.json` and `ieee.json`, and a refusal case for every kind)
- Status: LOCKED

### D12. JSON: only text and dates are text; every other kind is a real number

- Decision: in JSON only strings and dates and times are text. Every other numeric kind is a real JSON number with one canonical text: integers of every width (including 64 and 128 bit), floats, enums as integers, and the IEEE decimals as exact decimal number literals. Readers in double-based environments must use a lossless number parser. GUIDs and base64 bytes have no numeric form and stay text.
- Owner words: "No text things except for text and dates/times. Everything else goes as real numbers." (relayed by the Orchestrator, 2026-11-30)
- Date: 2026-11-30
- Ports: none
- Guard: `tools/SlotsCheck.Tests::TheManifestHoldsTheGuardGroupOfTheDesignLockAndTheFileRefusesEveryKind` (the group `golden-and-refusal` of `json-numbers.json`, and a refusal case for every kind)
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

- Decision: the Dart package targets native and dart2wasm. Both hold the 64-bit and wider kinds exactly. dart2js is unsupported for 1.0: the browser target is dart2wasm only, and no conformance run targets dart2js. OT-WIRE-701 (refuse, never handle inexactly) holds for any runtime that cannot hold a kind exactly; a Dart library's own guard against such a runtime is its way of meeting it, tested in that library's repository. (Amended 2026-12-06; the earlier text made a debug dart2js path a non-correctness target that refuses at start-up.)
- Owner words: "all apps compile to wasm, just debug not. Functionally not an issue, but for correctness production will get you the real deal." (relayed by the Orchestrator, 2026-11-30) and "dart2js is unsupported for 1.0; the browser target is dart2wasm only." (owner decision, 2026-12-06)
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
- Guard: `tools/SlotsCheck.Tests::TheIeeeVectorsRefuseEveryOtherFormOfAnInteger` (`ieee.json` refuses `non-shortest`, `range` and `wrong-type`, the other forms of an integer)
- Status: LOCKED

### D19. MessagePack objects are positional arrays, unions are `[case rank, members]`

- Decision: a MessagePack object is an `array` of exactly N items, one per member, in the D17 order; the position is the rank of the member under the D17 sort key (level, then members with `Order` ascending, then the rest by ordinal UTF-8 name), `Order` is a sort key and not an index (OT-WIRE-523, 524), there are no holes and no names, and a null member is `c0`. A union is an `array` of an integer tag, the rank of the case id by UTF-8 bytes, followed by that case's members (OT-WIRE-530, 531). A `json` tree is a MessagePack value tree of the same strictness (OT-WIRE-540, 541). The JSON form stays a name-keyed object in the same member order. A minor catalog version adds types, operations and hubs only, never members, so positions are a stable contract; they are pinned by the last released catalog and the drift guard (OT-WIRE-528). A partial record-hub update is its own patch type, never a partly filled record. The change of JSON key order for REST bodies belongs to the single cut that moves every wire to its strict form.
- Owner words: the owner answered yes to questions O1 to O5 of `messagepack-layout.md`, each as recommended, and approved P15 (relayed by the Orchestrator, 2026-12-01 07:50 EST; the relay gives the answers, not a sentence to quote).
- Date: 2026-12-01
- Ports: `OpenTransport.NET` and `OpenTransport.Dart` S1c and S4c implement it; the design document is `messagepack-layout.md` in the planning notes
- Guard: `vectors/objects.json` (every MessagePack object, union and `json` vector active, none `pending-owner`); `tools/SlotsCheck.Tests::NoVectorIsPendingOwnerForP15`
- Status: LOCKED

### D20. A client generated from the spec holds a uuid as its language's strong type, never as a string

- Decision: the wire stays the strict lowercase canonical text on JSON, in URL paths and in query strings, and ext `0x11` on MessagePack (OT-WIRE-404, 405). Every client or generator built from the catalog, the slot table or an OpenAPI document holds a `uuid` as the strong type of its language (the `languages` column of `spec/slots.json`: C# `System.Guid`, Dart `package:uuid` `UuidValue`, Java `java.util.UUID`, Rust a `Uuid` wrapper, TypeScript a `Uuid` wrapper) and parses it at the boundary under OT-WIRE-405, refusing every other spelling (`non-canonical-text`). The strong type holds wherever a uuid occurs: as a member, a parameter, a return value, a list element, a map key or a map value (OT-WIRE-407). A `map` may have uuid keys besides string keys (OT-WIRE-511, 513, 514; point P29), and a string-typed `uuid` anywhere in generated code is a generator defect. The strong type of Dart is `package:uuid` `UuidValue` in the generated clients and in the OpenTransport.Dart library itself; the library's own `WireUuid` retires, and the type of C# is `System.Guid`. The strict reader refuses every spelling but the canonical lowercase text and the ext, and the writer writes the canonical lowercase text from the 16 bytes however the value was built.
- Owner words: "It's non-optional. String over the wire but strong types in every client that can represent them." and "it also means that C# gets Guids, of course, not strings, on clients that are generated from the spec file." (relayed by the Orchestrator, 2026-12-01; owner words as relayed). Amended (lock 11) by: "OpenTransport has both Dart and C# client implementations that read the spec JSON file and generate clients from it. Both use UuidValue and Guid respectively automatically as the deserialization types." and "The OpenTransport code should require strong types where the language supports it. Dart and C# do." and, as relayed, strong types for "list/set/map values and keys where the language allows" (relayed by the Orchestrator, 2026-12-01; owner words as relayed).
- Date: 2026-12-01
- Ports: `OpenTransport.NET`, `OpenTransport.Dart` and the adopters' generators
- Guard: `tools/SlotsCheck.Tests::EveryLanguageHoldsAUuidAsAStrongType`; `tools/SlotsCheck.Tests::ACSharpOrDartUuidThatIsNotTheOwnersTypeIsReported`; `tools/SlotsCheck.Tests::UuidKeyedMapsAreSpecifiedAndRefusedWhenAnyOtherKeyKindIsUsed`; the vectors `vectors/wire.json` `map.golden.uuid-keys-*`, `map.refuse.uuid-key-*` and `map.refuse.uuid-keys-*`, and `vectors/generator-diagnostics.json` `invalid-map-key.*`
- Status: LOCKED

### D21. Generated DTOs are immutable

- Decision: every DTO a generator builds from the catalog, the slot table or an OpenAPI document (an object, a closed generic, a case of a union) is an immutable value in every language that can express it (OT-WIRE-408). C#: a `sealed record` (a `record` where inheritance needs it) with init-only properties or positional parameters, `required` where the spec requires a member, collections typed `IReadOnlyList<T>`, `IReadOnlyCollection<T>`, or `IReadOnlyDictionary<K, V>` as the shape needs (no set type: the wire has no set kind, point P30), over an immutable or read-only backing, no public setter and no mutable field. There is no default value on the wire and none when a member is read (OT-WIRE-552). A generated client constructor may omit a member only where the catalog gives that member a clientDefault and the member's type is reachable only from requests (OT-CAT-110, OT-CAT-111); the writer still writes the member, and a reader still refuses a frame that omits it. The C# client keeps the member required and init-only and keeps the initializer; the Dart client takes the member as a named parameter with that default. Dart: immutable classes with `final` fields and `const` constructors where possible, `@MappableClass` of `dart_mappable` generating `copyWith`, equality, `hashCode` and `toString` (as `swagger_parser` does), with the generated methods limited so that `toMap`, `fromMap` and JSON of `dart_mappable` are not a second serialization form (the wire stays the strict OpenTransport codecs, D10) and so that the `toString` of a DTO prints no `uri` member (OT-WIRE-423; C#: the `PrintMembers` of the record leaves it out), and collections as unmodifiable lists and maps that throw on mutation. The generator test suites assert that a generated DTO has no public setter, no mutable collection type and no non-final Dart field (`docs/design/generator-requirements.md`). The runtimes' own value types (`UuidValue`, `System.Guid`, the wrappers) are immutable too.
- Owner words: "All DTOs in all languages that can should be records: on C# IReadOnlyCollection<> (IReadOnlyList/IReadOnlyDictionary as the shape needs) and init-only fields. The same is true for Dart, and in Dart you need to use generators: dart_mappable for copyWith etc., just like swagger_parser. DTOs are always immutable." (relayed by the Orchestrator, 2026-12-01; owner words as relayed)
- Date: 2026-12-01
- Ports: the generators of `OpenTransport.NET` (S2) and `OpenTransport.Dart`, and the adopters' generators
- Guard: `tools/SlotsCheck.Tests::GeneratedDtosAreImmutableAndTheGeneratorsAreHeldToIt`; the generator test suites of each language repository
- Status: LOCKED

### D22. Files are streamed on every transport

- Decision: A catalog declares a file transfer with the shapes `file-download` and `file-upload`. Both are served on WebTransport, WebSocket and REST. On a session a file is a `head` in a `MESSAGE` and its raw bytes in `DATA` frames, in both codecs. A REST download is the raw bytes of the file. A REST upload is the raw bytes of the file when the operation takes one file and no `request`, and `multipart/form-data`, the `request` first, otherwise; the operation's definition fixes the one form, and there is no query parameter and no option that selects another. (Amended 2026-12-31, C36; the earlier text carried a file as `FilePart` values on a session and in a REST upload, and had no `multipart/form-data`.)
- Owner words: "yes, and not only REST has to support this. OpenTransport has to support file uploading and downloading." (2026-12-26, relayed)
- Date: 2026-12-26
- Ports: `OpenTransport.NET`, `OpenTransport.Dart`, and `OpenEndpoints.Merge.OpenTransport`
- Guard: `conformance/scenarios/operations.json::file-upload-session`; `conformance/scenarios/operations.json::file-download-session`; `conformance/scenarios/rest.json::rest-file-upload`; `conformance/scenarios/rest.json::rest-file-download-get`; `conformance/catalog/files.catalog.json`; `conformance/catalog/refusals.json` (`active-media-type.*`)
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

### C11. Strong types everywhere: Dart UuidValue, uuid map keys

- Date: 2026-12-01
- Owner instruction: the two sentences quoted under D20 in C10 and, as relayed by the Orchestrator on 2026-12-01: "OpenTransport has both Dart and C# client implementations that read the spec JSON file and generate clients from it. Both use UuidValue and Guid respectively automatically as the deserialization types." and "The OpenTransport code should require strong types where the language supports it. Dart and C# do." together with the ruling "list/set/map values and keys where the language allows" (a strict lowercase-canonical reader that refuses every other spelling, conformance vectors for every refused spelling, and a guard that fails when a generated client holds a string for a uuid slot).
- Change: D20 amended. The Dart type of `uuid` in `spec/slots.json` is `UuidValue` (`package:uuid`) in the generated clients and in the OpenTransport.Dart library; `WireUuid` and the adapter package retire. `SlotsCheck` requires `System.Guid` for C# and `UuidValue` for Dart exactly, besides refusing a string type in any language. A `map` may have uuid keys (OT-WIRE-513, point P29; MessagePack key `fixext 16` code `0x11`, JSON key the canonical text, strictly ascending by the 16 bytes, which is the order of the texts); any other key kind than string or uuid is refused at generation time (OT-WIRE-514, diagnostic `invalid-map-key`). OT-WIRE-407 covers list elements, map keys and map values, and its test contract is in `docs/design/generator-requirements.md`. The wire form of `uuid` is unchanged; 45 vectors of `wire.json`, 4 of `objects.json` and 9 of `generator-diagnostics.json` are new.
- Evidence: `vectors/wire.json` (`map.*.uuid-key*`), `vectors/objects.json` (`ref.*.registry-*`), `vectors/generator-diagnostics.json` (`invalid-map-key.*`), `tools/SlotsCheck.Tests::ACSharpOrDartUuidThatIsNotTheOwnersTypeIsReported`.

### C12. Generated DTOs are immutable

- Date: 2026-12-01
- Owner instruction: the sentences quoted under D21 (relayed by the Orchestrator, 2026-12-01).
- Change: new decision D21 and rule OT-WIRE-408; the language notes of `list`, `map`, `ref`, `generic` and `union` in `spec/slots.json` name the immutable shapes; the generator test contract is `docs/design/generator-requirements.md`. The wire form does not change, so no vector changes. A C# `IReadOnlySet<T>` has no wire kind (point P30).
- Evidence: `tools/SlotsCheck.Tests::GeneratedDtosAreImmutableAndTheGeneratorsAreHeldToIt`.

### C13. A client constructor default does not change the wire

- Date: 2026-12-02
- Owner instruction: "A client-side named-parameter default for members the contract author marks as appended, on request types only, with one strict wire form untouched." (relayed by the Orchestrator, 2026-12-02; owner words as relayed)
- Change: D21 amended. `clientDefault` (OT-CAT-110, OT-CAT-111) is a generated-client constructor constant on a request-only type. The writer still writes the member. A reader still refuses a missing member (OT-WIRE-551, 552). No vector changes. The decisions taken inside that ruling are point P78.
- Evidence: `conformance/catalog/client-defaults.catalog.json`; `conformance/catalog/refusals.json` (the `client-default-*` cases); `tools/CatalogCheck`.

### C14. An operation can be marked anonymous

- Date: 2026-12-06
- Owner instruction: owner decision, 2026-12-06, on issue OpenTransport-archive#80, option (a): the catalog gets `security.anonymous` on an operation that lets an anonymous session (OT-SES-226) call it.
- Change: new optional `security: { "anonymous": true }` on an operation, rules OT-CAT-120 and OT-CAT-121, codes `anonymous-on-push`, `anonymous-on-record` and `anonymous-with-roles`; `conformance/scenarios/session.catalog.json` gained the hub `public` with the operations `Welcome` and `Submit`; OT-SES-226, 316 and 830 name the marker (OT-SES-830 also judges every `Authorization` header that is present), and `session.md` 10.7 projects an anonymous operation as `security: []`. The marker is on the operation only and has one form (`true` or absent); the shape and the interaction with roles are point P58. The wire of frames and values does not change. (Amended 2026-12-18, C32: replaced `security: { "anonymous": true }` with the unified three-state `security.roles` model where `null` is anonymous on operations only, `[]` and omitted `service.security` are fail-closed deny-all, and `[r1, ...]` requires at least one listed role; removed `anonymous-with-roles` and superseded P58 with P135.)
- Evidence: `conformance/catalog/anonymous.catalog.json`; `conformance/catalog/refusals.json` (the `anonymous-*` cases); `conformance/scenarios/session.json` (`anonymous-operation`); `conformance/scenarios/rest.json` (`rest-anonymous-operation`); `tools/CatalogCheck.Tests`.

### C15. dart2js is unsupported for 1.0

- Date: 2026-12-06
- Owner instruction: "dart2js is unsupported for 1.0; the browser target is dart2wasm only." (owner decision, 2026-12-06)
- Change: D15 amended; the D15 quotation of `protocol.md` section 4, OT-WIRE-701 and the Dart note of `int64` in `spec/slots.json` say that dart2js is unsupported for 1.0, that no conformance run targets it, and, in a non-normative note of OT-WIRE-701, that a Dart library's own guard is its way of meeting the unchanged MUST of OT-WIRE-701 and is tested in that library's repository. The wire and the vectors do not change.
- Evidence: `vectors/ieee.json::dart-wasm-and-native-runner` (the guard of D15, unchanged).

### C16. lockVersion 13, at publication

- Date: 2026-12-06
- Owner instruction: owner decision, 2026-12-06 (relayed by the Orchestrator): `lockVersion` moves once, at publication, with every change accepted since lockVersion 12 (C13).
- Change: `lockVersion` 12 to 13. The bump covers C14 and C15 and the accepted changes below that have no record of their own; their text, rules and vectors are already in the specification, and this record changes none of them:
  - P79, rule OT-SES-261, the refresh validation deadline (owner ruling 2026-12-04, commit 5bf17f2, OpenTransport-archive#28): a session rule and a row of the limits table; no decision of this lock changes. Scenarios: `conformance/scenarios/refresh.json::refresh-validation-deadline-expires` and `::refresh-validation-refusal-keeps-session` (timed exchanges, so no frame vector).
  - P80, rule OT-SES-227, a fault in the validation of `AUTHENTICATE` (owner decision 2026-12-06, commit 40b03e6, OpenTransport-archive#62 and OpenTransport-archive#63): the validation is bounded by the handshake budget of OT-SES-222, 10 s counted from the establishment of the session, with no option; a validator that does not return by then, throws or blocks its caller closes the session `internal-error` with no `PROBLEM`, and its result, a late one included, is discarded. A session rule; no decision of this lock changes. Scenarios: `conformance/scenarios/session.json::handshake-validation-deadline-expires`, `::handshake-validation-deadline-is-the-handshake-budget`, `::handshake-validation-throw-closes` and `::authenticate-refused` (a judged refusal, not a fault), with the harness action `throw-validation` of `conformance/scenarios/scenarios.schema.json` (timed exchanges, so no frame vector).
  - P81, a C# `System.Decimal` in a `decimal128` slot under the `fixed96` convert (owner selection 2026-12-05, confirmed by the owner decision of 2026-12-06; commit e01caee): a note in the C# column of `decimal128` in `spec/slots.json`; no new kind, rule or wire form. Vectors: the `convert` goldens `decimal128.golden.to-fixed96-min-value`, `decimal128.golden.from-fixed96-min-value` and `decimal128.golden.from-fixed96-cohort-kept` of `vectors/decimal-arith.json`.
  - The pattern paragraph of `spec/catalog.md` section 3 (commit 218363a, OpenTransport-archive#91): every pattern is matched as a JSON Schema 2020-12 `pattern` (ECMA-262), so a value that ends in a line feed does not match and `[0-9]` is the ten ASCII digits only, and a reader whose regular-expression engine reads otherwise MUST still give these answers. The owner confirmed on 2026-12-06 that this strict text rule stays in lock 13 (owner decision, 2026-12-06); it follows from the owner decision of the same day on issue OpenTransport-archive#87 to replace the schema engine and from the one-strict-form rule (D4, D16), and it is listed here because it changes what a conformant validator refuses: a reader on an engine whose `$` matches before a final line feed, or whose digit class takes other digits, accepted these catalogs before and refuses them now. Vectors: 16 refusal cases of `conformance/catalog/refusals.json`, the 15 `*ends-in-a-line-feed` cases and `schema.format-with-a-non-ascii-digit`.
  - OT-SES-613, when a client channel takes calls (owner decision, 2026-12-06, NET issue 93): a call the hub sends before the server has read the channel's `END` is not queued and never sent, and the hub is told it was not accepted, and "after it opened" in OT-SES-612 means after that moment; a session rule clarification, no decision of this lock changes. Scenario: `conformance/scenarios/hubs.json::client-channel-push-before-ready`.
  - OT-SES-262, an unsolicited `REFRESHED` or control `PROBLEM` (issue 58), and the OT-SES-226 sentence that an anonymous session's expiry is measured from the moment `AUTHENTICATED` is sent (issue 59): a client that reads a `REFRESHED` or a control `PROBLEM` while no `REFRESH` awaits an answer refuses it (`frame-order`) and closes the session `protocol-violation`; `expiresIn` of an anonymous `AUTHENTICATED` equals the maximum credential lifetime exactly. Session rule clarifications, no decision of this lock changes. The frame table row of `PROBLEM` and the list of OT-SES-105 now name the refused-`REFRESH` answer and the unsolicited frame, which the earlier text left unsaid (the row said only "before an authentication close"), and the section 12 row of the credential lifetime names the anonymous start. Owner-acknowledged 2026-12-08 (for the rule text, and for the deviation that no frame vector exists: the bytes of an unsolicited frame are those of an answered one, so rule 3's refusal vector is replaced by scenarios, as for the scenario-only `frame-order` refusals `second-open`, `message-after-end`, `duplicate-end`, `second-authenticate`, `refresh-before-ready` and `anonymous-session`). Scenarios: `conformance/scenarios/refresh.json::client-unsolicited-refreshed`, `::client-unsolicited-control-problem`, `::client-refreshed-on-anonymous-session`, `::client-second-refreshed-after-the-answer`, `::client-refreshed-after-a-refused-refresh` and `conformance/scenarios/session.json::anonymous-expiry-from-authenticated`.
- Not covered: the duplex hub fixture (OpenTransport-archive#60) adds no rule. The validation library, WASM host, document-size cap and banned-package gate (OpenTransport-archive#29, OpenTransport-archive#50, OpenTransport-archive#86), the capture tools and the no-host-or-port test (eb30113) and the replacement of the schema engine by Corvus.Text.Json (OpenTransport-archive#91) are tools, fixtures and tests, not decisions of this lock; apart from the pattern paragraph above, the engine replacement changes no normative text. The genericised names of 9cc864f are editorial.
- After 13: each change the owner makes later has its own change record (C17, C18 and any other before the next publication), and `lockVersion` 14 is the single bump that covers all of them.
- Evidence: the vectors named above; `tools/CatalogCheck.Tests`; `tools/SlotsCheck.Tests`.

### C17. A hub operation may be session-only

- Date: 2026-12-07
- Owner instruction: "Owner decision (2026-12-07): item 12, session-only hub operations" (relayed by the Orchestrator): catalog 1.0 must admit session-only unary and server-stream operations on a hub, so that a consuming application's hub operations of those shapes can move without being exposed as REST, and push channels (server-stream) stay on OpenTransport.
- Change: D1 amended and `lockVersion` 13 to 14. Decision relayed by the Orchestrator, 2026-12-07: 14 is the single next publication bump for the changes made after 13 (this record, C18 and any other before publication), because the header says a change needs `lockVersion + 1`; a later record in that window does not bump again. OT-CAT-061: a `unary`, a `server-stream` or a `client-stream` operation outside a hub still MUST list `rest` (`invalid-transports`); the same operation in a hub MAY omit it and list the session pair only (an operation of a hub still MUST list the session pair); `duplex` and `push` stay session-only and never list `rest`. `client-stream` follows the two shapes of the decision, because it is the third client-initiated non-duplex shape and the session protocol carries it like them. A session-only hub operation has no REST route: OT-SES-800 answers 405 `not-allowed` for it, like a `duplex`, and the OpenAPI document does not hold it (`session.md` 10.7). The session protocol needed no new rule for the calls themselves: `session.md` 5.2 and 5.3 already resolve and frame every operation that lists the session pair, and OT-SES-003 now says so. The wire of frames and values does not change, so no frame vector changes. Owner-acknowledged 2026-12-08 for the points that the relayed decision of 2026-12-07 does not name: the inclusion of `client-stream`, the omission of a session-only operation from the OpenAPI document, which leaves the document naming a `duplex` and a `push` through `x-opentransport` and no session-only unary or stream of a hub (no conformance case covers the document), and the 405 answer to a REST request before credentials, as for a `duplex`. They follow the instruction that a non-duplex client-initiated operation of a hub may omit `rest`.
- Evidence: `conformance/catalog/session-only-hub.catalog.json`; `conformance/catalog/refusals.json` (`invalid-transports.unary-without-rest` now a service operation, `invalid-transports.server-stream-without-rest`, `.client-stream-without-rest`, `.hub-server-stream-without-the-session`, `.hub-client-stream-without-the-session`; `.hub-operation-without-the-session`, `.duplex-over-rest` and `.push-listing-rest` unchanged); `conformance/scenarios/hubs.json` (`hub-session-only-unary`, `hub-session-only-server-stream`, `hub-session-only-client-stream`, `hub-session-only-needs-a-principal`); `conformance/scenarios/rest.json` (`rest-session-only-hub-operation`); `tools/CatalogCheck.Tests`.

### C18. A `uri` kind

- Date: 2026-12-07
- Owner instruction: "Owner decision (2026-12-07): item 13, a uri kind" (relayed by the Orchestrator, 2026-12-07; the relay gives the decision, not a longer sentence to quote): the language type `System.Uri`, and the equivalent of other languages, maps to a string-on-the-wire `uri` kind with a read-side rule.
- Change: new kind `uri` (35 kinds, point P82): rules OT-WIRE-420 to 422, the grammar in `spec/number-text.md` section 9, the `uri` row of `spec/slots.json` (no ext code: `str` on MessagePack and a JSON string, the forms of `string`), OT-WIRE-015 and OT-WIRE-028 name it, and `spec/catalog.md` lists it (27 leaf kinds, never a path parameter or a map key, no `clientDefault`). `lockVersion` stays 14: it is the single next publication bump that C17 introduced for every change made after 13 (the last line of C16, and the line after it). No decision of this lock changes: D4 (one strict wire form) holds, because the form is the `string` form and the reader refuses every text outside one grammar; D10 holds, because the kind has no option. The wire form of every other kind is unchanged. **A `uri` is an absolute URI with an authority** (`scheme://host[:port]` and a path, a query and a fragment; a bracketed IPv6 address or a hostname as the host; a scheme of 2 to 64 characters; a port of one digit or more, 0 to 65535; no user name, no IPvFuture), narrowed from RFC 3986 to the texts that `System.Uri`, `java.net.URI` and Dart `Uri` all hold by one pass test, so that a refusal never depends on the language (a second form otherwise, D4): **Orchestrator decision 2026-12-07 on P82 item 8, owner-acknowledged 2026-12-08**, not an owner quote. The owner decision names `System.Uri`, so a holder type per language is not taken (it stays the alternative, P82 "If flipped"). The exclusions are three shapes (a scheme of one character, which .NET reads as a DOS drive; a scheme of more than 64 characters, a limit of this grammar; an empty port) and seven scheme names (`data`, `file`, `mailto`, `net.pipe`, `news`, `uuid`, `vsmacros`, in any case), the result of a dated differential run (`tools/UriHoldCheck`, 2026-12-07: .NET SDK 11.0.100, OpenJDK 21.0.13.1, Dart 3.14.0), and a platform bug found later is handled by a change of the specification that adds the shape or the name, with its own record in this lock (readers of the new tag refuse what a writer of an older tag may have written). A consumer that needs `mailto:`, `urn:` or another URI without an authority uses `string`. Consumer risk (OT-WIRE-420): `javascript:void(0)`, a user name before the host and a percent-encoded host are refused, but `javascript:` with an authority (`javascript://example.com/%0aalert(1)`) is accepted, as are any other scheme, a host that other parsers read as an address or find no host in (`127.1`, `0x7f.1`, `0`), a second slash at the start of a path, a path that other parsers shorten (`%2e%2e`, in .NET too), a query that .NET reads as part of the path for `ftp` and three more schemes, and a percent-encoded NUL or line break; the consumer allow-lists the scheme and the host after its own parse. The serialization core scalar table, the catalog writer and the OpenAPI projection of each language follow in the language repositories (they pin a tag).
- Evidence: `vectors/wire.json` (`uri.*`, `list.golden.uris`, `map.golden.uri-values`, `nullable.golden.uri-*`, 350 `uri` cases), `conformance/scenarios/operations.json` (`uri-round-trip`, `uri-relative-reference`, `uri-with-a-space`, `uri-wrong-type`, `uri-null-in-a-non-nullable-member`), `conformance/catalog/refusals.json` (`invalid-map-key.uri`, `invalid-parameter-type.uri`, `client-default-ineligible.uri`), `tools/SlotsCheck.Tests`, `tools/CatalogCheck.Tests`, `tools/UriHoldCheck` (the pass test of the platform URI types).

### C19. Package publication moves to the release train

- Date: 2026-12-08
- Owner instruction: "Owner decision (2026-12-08): publication plan accepted" (relayed by the Orchestrator, 2026-12-08; the relay gives the decision, not a longer sentence to quote): the beta plan as recommended: twelve NuGet packages plus the OpenSerializers and OpenEndpoints packages now, the Dart packages without the native one, ONE lockstep release procedure, no author signing, provenance attestation in the first beta and an SBOM before 0.1.0, the beta before the post-beta items; nothing is published without the owner's approval click, and no credential for a package registry stays on an agent host.
- Change: D5 amended (its title and decision text). Under `lockVersion` 14 (the single bump of C17). Packages are published by the release train of `OpenTransport.NET` (`.github/workflows/release.yml`, `Scripts/ReleaseTrain.cs`, `docs/release.md` there) for all five repositories, in dependency order with one version, in the environment `nuget-publish`; the Dart packages by the workflow of `OpenTransport.Dart` in the environment `pub-publish`. The release workflows of OpenTransport.Quic, OpenSerializers and OpenEndpoints are deleted; the workflows of this repository keep the tag and the GitHub Release and no longer push to a registry. The spec workflows still attach the packed `.nupkg` files to the spec repository's GitHub Release, although the repository rule above says a tarball (no tarball is built); that is the existing behaviour and the owner kept it (2026-12-08).
- Evidence: `OpenTransport.NET` commit `b880f8e3086b6ce34f28f117addd6912646a9bc0`; `OpenTransport.Dart` commit `cf037c2b9ead463aba556476fe08e536e4909ce8`; the removals in this repository (`def4b2c`), `OpenTransport.Quic` (`1993035`), `OpenSerializers` (`2a3533f`) and `OpenEndpoints` (`9893781`).

### C20. lockVersion 15: the wire rules of the pre-beta review

- Date: 2026-12-13
- Owner instruction: "lockVersion 15 lands in beta.1" and "He allows the spec rule changes, the lockVersion 15 bump and the one new public API line (OperationCall.TryRetain, OpenTransport.NET issue 150) in beta.1, so the version is finished and the beta is cut after." (owner decision of 2026-12-13, relayed by the Orchestrator; the relay gives the decision, not a longer sentence to quote)
- Change: `lockVersion` 14 to 15. 15 is the single bump for every change of this version: the later records (C21 and any after it) say "lockVersion stays 15" and add their own text, as C18 did under 14. This record holds the first set, the wire and uri rules of the specification, the corrected guards of the lock and the strike of sets from D21; none of them changes a form that a conforming reader accepts, and each refusal is pinned by vectors:
  - OT-WIRE-601 (issue 6, point P83): a reader MUST NOT reserve storage from a declared length or count. The reservation is the rule's own subject for an `array` and a `map`; a `str` or `bin` may be read into storage of its checked length. The two minimums of the check (n bytes for an array, 2n for a map) are the check itself and stay; the per-entry minimum of a `uuid` key was considered and rejected because it would change the first fault of four existing vectors, the new `fixext 1` case and the passing boundary vector for no accepted body, and the boundary vectors `map.refuse.uuid-keys-count-passes-two-bytes-per-entry` and `map.refuse.uuid-keys-count-above-two-bytes-per-entry` pin the numbers. The header vectors `map.refuse.map32-count-exceeds-body` and `map.refuse.uuid-keys-map32-count-exceeds-body` pin the check only: that no storage is reserved from a count is not a property of bytes, and the allocation test of each language repository asserts it (`docs/design/generator-requirements.md`).
  - OT-WIRE-513 and OT-WIRE-012 (point P83 notes, issue 1): the wording of the ext refusals of a `uuid` map key, and of any ext slot, follows OT-WIRE-007 step 3 (a `fixext 1`, an `ext 8`, an `ext 16` and an `ext 32` are `ext-mismatch` whatever their code). OT-WIRE-512 (issue 179 of OpenTransport.NET): a key is judged where it ends, before the colon after it. Vectors: `map.refuse.uuid-key-fixext-1-format`, `.uuid-key-ext16-format`, `.uuid-key-ext32-format`, `map.refuse.uuid-key-out-of-order-before-the-colon-json`, `.uuid-key-repeated-before-the-colon-json`, `.uuid-key-not-canonical-before-the-colon-json`, `map.refuse.key-out-of-order-before-the-colon-json`, `.key-repeated-before-the-colon-json`.
  - OT-WIRE-514 (issue 2): a type parameter is refused as a map key where the generic declares it, and a closed generic is refused as a key (the diagnostics cases now carry the `parameters` of a generic). Cases of `generator-diagnostics.json`: `invalid-map-key.type-parameter`, `.type-parameter-closed-with-uuid`, `.closed-generic`, and `accept.type-parameter-as-a-map-value`.
  - OT-WIRE-422 (issue 63) and new OT-WIRE-423 (issue 65, point P84): no refusal exists for a text a platform URI type cannot hold (the tripwire is the harness and the SDK pin); a failure that happens anyway is contained to the call and its message, which holds the text, is passed on nowhere; no text of a `uri` value is put in a refusal reason, finding, exception message or log, a generated `toString` included (D21 says so). OT-WIRE-420 names the browser and operating-system URL handler as a consumer that parses again. OT-WIRE-007 now requires a reader to write escaped any segment of a path in a refusal that holds a `map` key or a `json` member name (peer text); like OT-WIRE-423 it is a property of code, asserted by the second test of `docs/design/generator-requirements.md`, section OT-WIRE-423 and OT-WIRE-601.
  - `decimal-arith.json` gains `decimal128.golden.from-fixed96-negative-zero` (issue 42, 118 cases). The key kind of the OpenAPI `map` row stays the presence of `propertyNames` (issue 4, point P85); the Dart `decimal128` note names a conversion to the `Decimal` of package:decimal a convenience outside the conformance surface (issue 44, point P86).
  - Issue 5 (point P89): the `uuid` positions the generator guard of OT-WIRE-407 needs are in `conformance/catalog/rich.catalog.json`, asserted by `tools/CatalogCheck.Tests`; the vector fixture does not change.
  - D21 amended (issue 8, point P30, option (a), already the recorded default): there is no set type in a generated DTO; `IReadOnlySet<T>` and Dart sets leave the decision text. The wire is unchanged.
  - Guards (issue 55, point P88): the six guard lines (seven markers) whose marker occurs in no file name tests that read the property: the guard groups and the refusals of the vector files (D4, D11, D12, D18) and the four workflow files, each pinned byte for byte, comments included (D5: the gate step of `release-production.yml`; D6: no workflow reviews a pull request). The guard lines of D4, D5, D6, D11, D12 and D18 now name tests of `tools/SlotsCheck.Tests` that read the workflow files and the vector files and fail when the property is gone (a marker word alone would stay green when the property was removed). `slots-check guards` runs in the default run of `tools/SlotsCheck` and a test reads the real DESIGN-LOCK.md.
- Evidence: `vectors/wire.json`, `vectors/decimal-arith.json`, `vectors/generator-diagnostics.json` (the ids above); `tools/SlotsCheck.Tests`; `tools/VectorGen.Tests`.

### C21. Catalog budgets and the finding sets of the catalog rules

- Date: 2026-12-13
- Owner instruction: the instruction quoted under C20 (the spec rule changes of lockVersion 15, relayed by the Orchestrator, 2026-12-13). `lockVersion` stays 15.
- Change: no decision of this lock changes; the text of `spec/catalog.md` states what was left to each implementation.
  - OT-CAT-022 and OT-CAT-111 (issues 13, 9 and 75, points P90): a closed use is a template named with its arguments; every closed use of a catalog is counted once, wherever it is written or reached; a catalog has at most 16,384 distinct closed uses and no closed use of more than 1,024 parts; the one `generic-instantiation-limit` is reported once at the first place that reaches a limit. The budget per use site (512), the work budget of the finite-value check (100,000) and the step count, the depth and the text stops of the reachability walk (8,192, 64 levels, 4,096 characters) are gone: a use that still names a type parameter is not a closed use, the closed members of a closed use are counted before they are built (1,024 parts each, 1,048,576 in all), and every other work of a check is bounded by the size of the catalog and these numbers. A reader keys what it keeps of a closed use by its structure, never by its text. An expression of more than 129 syntactic levels is refused where it is read. Cases: `generic-instantiation-limit.closed-use-past-1024-parts`, `generic-instantiation-limit.one-closed-use-past-the-count`, `generic-instantiation-limit.parts-of-the-closed-members-past-the-budget`, `client-default-on-read.walk-reaches-a-refused-closed-use`, `client-default-on-read.walk-reaches-a-closed-use-past-the-parts-budget`, `client-default-on-read.walk-stops-at-an-unknown-argument`, `duplicate-type-name.two-objects`; the fixture `closed-uses-at-the-limit.catalog.json`.
  - OT-CAT-023 (OpenTransport.Dart issue 77, point P91): the finite-value check judges every type except what another rule refused at its own place; the findings of OT-CAT-022 and of the rules that refuse a name stand next to the `uninhabitable-type` findings of the rest of the catalog. The finite-value check judges a template once, as written, with the arguments of the parameters it requires, and closes no use. Cases: `uninhabitable-type.generic-requiring-itself-through-an-argument`, `uninhabitable-type.next-to-a-limit`, `uninhabitable-type.next-to-a-non-regular-generic`, `.next-to-an-arity-mismatch`, `.next-to-an-unknown-parent`, `.union-whose-cases-need-each-other`.
  - Section 1 of the catalog (OpenTransport.Dart issue 37, point P92): a document fault (a number that is not canonical, `invalid-text`, a shape the schema refuses) has those findings and no other. Cases: `schema.client-default-fraction-on-a-boolean`, `.client-default-fraction-on-a-decimal128`, `.client-default-exponent-on-an-int32`.
  - OT-CAT-012 (issues 50 and 51, point P93): the pattern paragraph has its rule id; `schema.format-with-a-non-ascii-digit` is a pin and says so.
  - Malformed `security` of a service or a hub (issue 78, point P94): 12 cases (11 and one with an anonymous operation), all `schema`, and a malformed hub `security` next to an anonymous operation is `schema` alone. Cases: `security-malformed.*`.
  - Client-default vectors of issues 22, 23 and 25 (no rule changes): `client-default-on-read.push-request`, `.through-a-list`, `.through-a-map`, `.through-a-map-with-uuid-keys`, `.through-a-nullable`, `.template-as-request-and-response`, `client-default-ineligible-and-on-read.list-member-of-a-response-type`.
  - The OpenAPI `schema` findings of the validation library are leaf findings (issue 48, point P95): a tool detail of `src/OpenTransport.Validation`, no normative text. `ValidationOptions.MaxWork`, `MaxInstantiations`, `MaxReachabilitySteps`, `MaxNesting`, `MaxNodes` and `MaxReachabilityDepth` are removed (they were unshipped, and the first and the third counted what is no longer counted).
- Evidence: `conformance/catalog/refusals.json` and `closed-uses-at-the-limit.catalog.json`; `tools/CatalogCheck.Tests`; `tools/OpenTransport.Validation.Tests`.

### C22. Session limits, stalled writes, the client rules and the REST token

- Date: 2026-12-13
- Owner instruction: the instruction quoted under C20 (the spec rule changes of lockVersion 15, relayed by the Orchestrator, 2026-12-13). `lockVersion` stays 15.
- Change: no decision of this lock changes; the rules below close what `spec/session.md` left to each implementation. Each has scenarios and the harness steps of `conformance/scenarios/README.md`.
  - OT-SES-930 and the limits of section 12 (issues 26, 27 and 143 of OpenTransport.NET, points P99 and P104): four caps and the refusal of each (a stream resets `overloaded`; the control stream over 16 KiB read and not judged, the session byte budget and the accept queue of the operation cap plus two close `overloaded`); every queued frame is charged its payload plus 64 bytes; the term "session cap" means the number of sessions only. Scenarios: `ws-accept-queue-full-closes-overloaded`, `ws-control-queue-over-cap-closes-overloaded`, `ws-small-frames-are-charged-their-overhead`.
  - OT-SES-942 and OT-SES-943 (issues 36 and 37, point P105): a close does not wait for a write of the side, and the 2 s are normative; a frame written to the WebSocket and not taken for 30 s aborts the transport and reports `overloaded`; a stream cancel never abandons a frame on the wire. Scenarios: `ws-close-answered-while-a-frame-write-is-held`, `ws-frame-the-peer-does-not-take-ends-the-session`, `ws-cancel-does-not-abandon-a-frame-on-the-wire`.
  - OT-SES-944 (OpenTransport.NET issue 137, point P116): a terminal frame the session writes itself on an operation stream (and a handler's own terminal frame) is bounded by the server option `terminalWriteDeadline`, five seconds when unset, greater than zero and at most 30 seconds; at the deadline the stream is reset `internal-error` and its operation slot is released; a limits row. Scenarios: `session.json::terminal-write-deadline-zero-refused`, `::terminal-write-deadline-negative-refused`, `::terminal-write-deadline-above-30-seconds-refused`, `::terminal-write-deadline-at-30-seconds-accepted`, `record-hub.json::record-open-refusal-the-peer-never-reads-resets-internal-error`, `client.json::client-channel-reset-internal-error-is-opened-again`.
  - OT-SES-005 and `maxSessions` (issue 39, point P96): the session cap is a required option with no default; 503 with no body. Scenarios: `connect-over-the-session-cap-is-503`, `connect-while-the-host-drains-is-503`, `max-sessions-below-one-refused`. Scenarios `max-sessions-unset-refused` and (OT-SES-930, section 12) `session-buffer-bytes-above-16-mib-refused`.
  - OT-SES-227 and OT-SES-261 (issues 33 and 30, point P97): a runtime that cannot preempt meets the bound for every validator and hook that yields and documents that a blocking one is outside it; `stall` and `stall-validation` yield; OT-SES-261 ends on any end without a result. Scenarios: `handshake-validation-returns-near-the-deadline-accepted` and `handshake-validation-returns-near-the-deadline-refused`.
  - OT-SES-403 and OT-SES-404 (issues 31 and 32, point P98): what a client reports for a `PROBLEM`, and the text of a problem is untrusted. No server character or length rule (the other option, a wire change, is rejected). Scenarios: `client-reports-the-problem-of-a-unary-call`, `client-reports-the-problem-of-a-stream-after-its-items`. Scenario `operations.json::client-refuses-a-problem-with-a-status-outside-the-table`.
  - OT-SES-030 and OT-SES-031 (issues 34 and 38, point P100): the address comes from the caller; a client refuses cleartext to a remote host before any connection or lookup. Scenario: `client-cleartext-addresses` (`client.json`). Scenarios `client-follows-no-redirect-off-its-origin` and `client-asks-no-proxy-for-a-cleartext-loopback-connection`.
  - OT-SES-700 and OT-SES-705 (issues 41 and 28, points P101 and P102): the first message of an open is the record as read, a change or deletion during the open follows it, a refused open reveals nothing; a client whose application stops listening keeps following until the handle ends. Scenarios: `open-race-change-during-the-open`, `open-race-delete-during-the-open`, `open-race-refused-open-reveals-nothing`, `record-client-stops-listening-and-keeps-following`.
  - OT-SES-830 (issues 46 and 45, point P103): the REST token has the bound of the session token, 8,192 bytes; the scenario format writes a repeated request header as an array. Scenarios: `rest-bearer-token-at-the-limit`, `rest-bearer-token-over-the-limit`, `rest-two-authorization-fields`.
  - OT-SES-910 and OT-SES-940 (issue 40, point P106): a frame after the sender's own terminal frame is `frame-order`, reset `frame-error`, never `overloaded`; only a whole message, a ping or a pong restarts the 30 s silence timer. Scenarios: `framing.json::message-after-end` cites OT-SES-910; `ws-partial-message-is-no-activity` pins the silence timer.
  - OT-SES-260 (issue 16): the opening sentence says a callback is never required, not that the behaviour must not depend on one.
  - Issue 29 is answered with no scenario (point P107). Issue 15 is answered by the text of OT-SES-259 for the WebSocket and by a test of each language (point P108).
- Evidence: `conformance/scenarios/*.json` (the ids above); `conformance/scenarios/scenarios.schema.json`; `tools/CatalogCheck.Tests` (every scenario file conforms to its schema).

### C23. What happens to a call: a handler that returns, a client that cannot encode, the collected client stream, the OpenAPI text of a kind

- Date: 2026-12-13
- Owner instruction: the instruction quoted under C20 (the spec rule changes of lockVersion 15, and the one new public API line `OperationCall.TryRetain` of OpenTransport.NET issue 150, which that library implements; this repository adds no API). `lockVersion` stays 15.
- Change: no decision of this lock changes.
  - OT-SES-334 (OpenTransport.NET issue 138, point P109): a handler never has to end its call; when it returns with no terminal frame and no reset the server ends the direction with `END` if the row of its shape is complete and with `PROBLEM` 500 `internal-error` otherwise. Scenarios: `handler-returns-without-a-response-is-500`, `handler-returns-after-items-ends-the-stream`, `handler-returns-before-the-client-ends-a-duplex-cancels-the-client-direction`.
  - OT-SES-343 (OpenTransport.NET issue 154, point P110): a client that cannot encode writes nothing and reports the reason; an unopened call is never opened, an open call is reset `cancel`, a record patch leaves the stream usable. Scenarios: `client-cannot-encode-its-request-opens-nothing`, `client-cannot-encode-a-later-message-resets-cancel`.
  - OT-SES-930 and OT-SES-341 (OpenTransport.NET issue 150): what a server keeps for its application, the collected messages of a client stream, is charged to the per-session byte budget from the moment it is kept until the call ends, so no call has a total without a bound; a `MESSAGE` is judged when its frame is read, an empty one is `under-read` at once. Scenarios: `client-stream-collected-messages-are-charged-to-the-budget`, `client-stream-empty-message-refused-at-once`; the charge is OT-SES-353 and holds on every transport: the payload plus 64 bytes for each value in the message, whether the server keeps it decoded or as bytes.
  - OT-SES-223 (OpenTransport.NET issue 188 and OpenTransport.Dart issue 90, point P112): a server has sent `AUTHENTICATED` when the transport has accepted the frame for sending, not when the write completes, and a stream that arrives after that moment is never refused for readiness. The server MAY keep the stream unread until the write completes (the 10 s of OT-SES-510 run). Scenario: `stream-after-authenticated-is-served-when-the-write-completes-late`.
  - OT-SES-224 and section 12 (OpenTransport.NET issue 185 and the Dart handshake overflow, point P113): the server option `maximumCredentialLifetime` is one hour by default, at least 30 seconds (the floor of the refresh schedule) and at most 24 hours, and a server refuses any other value before serving; a limits row; and the same 24 hours, 86,400,000,000 microseconds, is the bound of `expiresIn` in OT-SES-111, which a client refuses above with `protocol-violation` (one number in two places that name each other). Scenarios: `session.json::authenticated-expires-in-at-the-ceiling-is-read`, `::authenticated-expires-in-above-the-ceiling-closes`, `::authenticated-expires-in-zero-closes`, `::maximum-credential-lifetime-below-30-seconds-refused`, `::maximum-credential-lifetime-above-24-hours-refused`, `refresh.json::client-refreshed-above-the-ceiling-closes`.
  - OT-SES-263 (OpenTransport.Dart issue 75 and OpenTransport.NET, point P114): a token provider that throws on an automatic refresh is a failed refresh; the retry schedule is 5 s, 10 s, 20 s, 40 s and then 60 s, shared with refused refreshes. Scenario: `refresh.json::client-token-provider-throws-on-automatic-refresh`.
  - OT-SES-264 (OpenTransport.Dart issue 75 and OpenTransport.NET, point P115): a client that loses its control stream, or whose write of a control frame fails, ends the session as a lost connection reported `going-away`; no call is opened afterwards and a failed refresh write is not rethrown. Scenarios: `refresh.json::client-loses-its-control-stream-and-ends-the-session`, `refresh.json::client-refresh-write-fails-ends-the-session`.
  - The OpenAPI schema of a kind (OpenEndpoints issue 52, point P111): the `time` row loses its `format` member, which contradicted its own pattern; the schema of every kind admits a superset of its text and says so; no member states the text a second time; a `decimal128` is a JSON number. The strict text is unchanged, and the owner decision of 2026-12-06 on `decimal128` stands.
- Evidence: `conformance/scenarios/operations.json`, `session.json` and `refresh.json` (the ids above); `spec/slots.json` (the `time` row).

### C24. The catalog rules of the open issues: joiners, generated names, the shape of an operation, order and comparisons

- Date: 2026-12-14
- Owner instruction: "every open issue for this version is FIXED, not deferred: an issue records a finding, it never defers it" (the maintainer's binding rule, relayed by the Orchestrator, 2026-12-14; the relay gives the rule, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes. The rules below close what `spec/catalog.md` and `spec/session.md` left open; each has vectors or scenarios, and a point of `docs/design/s0-open-points.md`, except the clarification of OT-SES-332 and the added vectors of OT-CAT-023. They change what a conformant validator refuses or reports, so they are listed here, as C16 lists its pattern rule.
  - OT-CAT-011 (issue 14, point P117): U+200C and U+200D are allowed where a script needs them (after a virama; a non-joiner between two letters of a cursive script that join; a joiner inside an emoji sequence) and refused elsewhere; `spec/free-text-joiners.json` holds the sets (Unicode 17.0). Accepted: `conformance/catalog/joiners.catalog.json`; refused: the cases `invalid-text.joiner-*` and `invalid-text.non-joiner-*`.
  - OT-CAT-095 (issue 10, point P118): the parameters and members that a generator adds (`request`, `cancellationToken`, `call`, `session`, `OpenClientChannel`) are refused as a path parameter (`reserved-parameter-name`) or an operation name (`generated-name-collision`); the name of an operation `Read` plus a push is no clash. Accepted: `generated-names.catalog.json`; refused: `reserved-parameter-name.*`, `generated-name-collision.operation-session`, `.hub-open-client-channel`.
  - OT-CAT-064 (issue 12, N5, point P119): a `request` and a `response` are never a `nullable` (`nullable-operation-type`). `client-default-on-read.through-a-nullable` now reaches its type through a member.
  - OT-CAT-096 (issue 12, N2, point P120): the name of a closed generic in a document is `Name_Arg_Arg` (a kind as the catalog spells it). Vectors: `conformance/catalog/derived-names.json`.
  - OT-CAT-060 (issue 12, N3, points P121 and P60): `method` exists exactly when `rest` is listed; a `push` has no `request`. Every catalog of the repository is rewritten (327 refusal cases change: 337 `method` keys and 5 push `request` keys go, and the case `client-default-on-read.push-request` goes, with no push request left to carry a default; the vectors of issue 22 for a template, a list, a map and a nullable stay).
  - OT-CAT-063, OT-CAT-122 and OT-CAT-070 (issue 12, N10 and N11, point P122): `problems` and `roles` ascending (`problems-order`, `roles-order`), and one root path per hub (`duplicate-path`).
  - OT-CAT-090 and OT-CAT-100 (issue 12, N4 and N9, point P123): identical is equal as a JSON value; what is frozen within a major is everything but the texts; the drift guard accepts the addition of an operation or a hub to an existing service, which the library refused. Vectors: `conformance/catalog/pairs.json`.
  - OT-CAT-013 (issue 12, N8, point P124): the layers of judgement and the order of the findings. Cases: `unsupported-format.rule-faults-are-not-judged`, `findings-order.pointer-text-not-index`; `refusals.json` is read in that order.
  - OT-CAT-001 and OT-CAT-021 (raised by the OpenTransport.Dart reader review, point P125): an integer token has at most 40 characters, sign included, and a type has at most 64 ancestors (`parent-chain-too-deep`). Accepted: `integer-limits.catalog.json`, `parent-chain-at-the-limit.catalog.json`; refused: `schema.integer-token-of-41-characters`, `schema.negative-integer-token-of-41-characters`, `parent-chain-too-deep.sixty-five-ancestors`.
  - OT-SES-922 (OpenTransport.NET issue 139, point P126): a `RESET` is answered at most once and an answer is never answered; a `RESET` for an id with no stream (over, or reset and answered) is dropped and the session goes on. A `RESET` for an id that was never opened closes the session (OT-SES-901 and 910), and a `RESET` is the one frame allowed after the terminal frame of its direction (OT-SES-105). Scenarios: `ws-reset-after-its-answer-is-dropped`, `ws-reset-after-the-end-of-the-call-is-dropped`, `ws-reset-for-an-id-never-opened-closes-the-server`, `ws-reset-for-an-id-never-opened-closes-the-client`.
  - OT-CAT-071 (found by the security review of the merge tools, point P127): the `pattern` of a service, a hub and an operation has at most 8,192 code points (`schema`). Accepted: `pattern-limits.catalog.json`; refused: `schema.service-pattern-one-over`, `schema.hub-pattern-one-over`, `schema.operation-pattern-one-over`.
  - OT-SES-332 (raised by the OpenTransport.Dart reader review, no point: the text only says which case it meant): a server that answers an `OPEN` as soon as it reads it, as for a refused client channel, sends the stop (`RESET` `cancel` on the WebSocket, `STOP_SENDING` on WebTransport) after its `PROBLEM`, whatever the client sends next; one that read the client's `END` first has nothing to stop. The scenarios that show a refusal while judging an `OPEN` list the `OPEN`, the `PROBLEM` and the stop, with no client `END` before the answer: `client-channel-second-open`, `client-channel-forbidden` and `client-channel-of-hub-without-push` and `hub-session-only-needs-a-principal` (`hubs.json`), `open-unknown-id` and `open-forbidden` (`record-hub.json`), `unknown-operation`, `rest-only-operation`, `operation-key-is-exact`, `open-push-operation`, `bad-parameter` and `forbidden` (`operations.json`), `anonymous-operation` and `anonymous-session` (`session.json`), `refresh-promotes-roles` and `refresh-demote-unary-finishes` (`refresh.json`), and `trailing-bytes-in-payload` and `json-whitespace-in-payload` (`framing.json`, where the 400 comes before the client's `END`); the three scenarios of `refresh.json` that end a record stream with a 403 (`refresh-demotes-ends-stream`, `refresh-demote-deadline-expires`, `refresh-hook-throw-closes`) and `patch-validation` (`record-hub.json`) list the stop too, because the client's direction is open; the behaviour of OpenTransport.NET (`SessionServer.cs`) is the one the text now states. (Amended 2026-12-18, C32: `refresh-demotes-ends-stream` moved to `v1/alerts/client` with no `stopSending` after the client's `END`.)
  - OT-CAT-023 (OpenTransport.Dart issue 77, items 1 to 4; vectors only, no rule changes): what a catalog reports together is pinned by `uninhabitable-type.next-to-a-non-regular-generic`, `.next-to-an-arity-mismatch`, `.next-to-an-unknown-parent` and `.next-to-a-limit` (already on main, with the budget vectors and `closed-uses-at-the-limit.catalog.json` that follow), the total budget of OT-CAT-022 by `generic-instantiation-limit.one-closed-use-past-the-count`, `.parts-of-the-closed-members-past-the-budget` and `closed-uses-at-the-limit.catalog.json`, and the union rules by `uninhabitable-type.union-whose-cases-need-each-other` (on main) and, new in this change, `finite-unions.catalog.json` (accepted), `uninhabitable-type.union-whose-only-case-needs-its-union` and `.union-whose-own-member-needs-its-case`.
  - OT-WIRE-500 (issue 12, N12) loses the default `int32` that a catalog never had; `catalog.md` section 7 names `session.md` section 10 as the REST projection (N13).
  - Already on main, with the evidence in issue 12: N1 (OT-CAT-120 and 121), N6 (`schema.minus-zero`), N7 (`invalid-text.lone-surrogate-*`), N14 (section 1 of the catalog and `generator-requirements.md`), N15 except three positions that `rich.catalog.json` now holds.
- Evidence: `conformance/catalog/refusals.json`, `pairs.json`, `derived-names.json` and the fixtures named above; `tools/CatalogCheck.Tests`; `tools/OpenTransport.Validation.Tests`.

### C25. Local problems of a client (OT-SES-412)

- Date: 2026-12-14
- Owner instruction: none new; recorded under the rule quoted under C24 and the instruction quoted under C20. The request is the spec item of the OpenTransport.NET client alignment (its pull request 204), relayed by the Orchestrator, 2026-12-14 (the relay gives the request, not a longer sentence to quote). `lockVersion` stays 15.
- Change: no decision of this lock changes. `spec/session.md` states that a client may give its application a problem that it builds itself for a failure that never travels on the wire, and lists the two that exist: 503 `token-provider-failed` (OT-SES-263) and 503 `connection-lost` (OT-SES-264), with the protocol's type prefix. The two codes are reserved: a server never sends them, a client refuses a `PROBLEM` whose `type` is one of them (byte for byte) as it refuses a status outside OT-SES-401 (control stream closed `protocol-violation`, operation stream reset `frame-error`, reason `range`), and a server answers a handler's problem of such a type with 500 `internal-error`. Point P128.
- Evidence: `spec/session.md` OT-SES-263, 264, 404, 410 and 412 and the list of problem codes of section 16; scenarios `client-refresh-answered-with-a-local-problem-closes`, `client-automatic-refresh-answered-with-a-local-problem-closes`, `client-reads-a-local-problem-on-a-call` and `application-problem-of-a-local-code`; `range` is now in `frameReason` of `scenarios.schema.json`, whose `reason` description and the README row of `expect-refresh-failed` name the local codes; the fixture `session.catalog.json` lists 503 for `Get`.

### C26. A bound on the ids that wait for an answer to a `RESET` (OT-SES-923)

- Date: 2026-12-14
- Owner instruction: the maintainer allowed spec rule changes for this version (relayed by the Orchestrator, 2026-12-14; the relay gives the permission, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes. A side on the WebSocket holds at most 1,024 ids of operation streams that it reset and whose answer it has not read, as the number alone (a `RESET` that is itself an answer, or that follows the peer's terminal frame, holds none); the `RESET` that would make the 1,025th closes the session `overloaded` instead (a row of section 12, a fixed number, no option). It closes a gap that OT-SES-920 left: a peer that never answers made the other side hold an unbounded number of entries. Point P129.
- Evidence: `spec/session.md` OT-SES-923, OT-SES-920 and 930 (cross references) and the row of section 12; scenarios `ws-reset-awaiting-answer-cap-closes-overloaded`, `ws-reset-answer-frees-a-place-in-the-count`, `ws-reset-answers-do-not-accumulate`, `ws-reset-that-answers-holds-no-id`, `ws-client-reset-awaiting-answer-cap-closes-overloaded` and `ws-client-reset-after-the-terminal-frame-holds-no-id` (withdrawn, point P134; replaced by `ws-client-reset-after-the-terminal-frame-of-an-open-record-holds-no-id`) (`conformance/scenarios/websocket.json`); OT-SES-920 defines the end of a direction (the write of its terminal frame has started); `count` on the `reset` step, on any frame step and on the `call` step of `scenarios.schema.json` and the README.

### C27. The unit of the parse-depth guard of a type expression (OT-CAT-022, OT-CAT-053)

- Date: 2026-12-14
- Owner instruction: the maintainer allowed spec rule changes for this version (relayed by the Orchestrator, 2026-12-14; the relay gives the permission, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes. The guard that a reader of type expressions applies before it builds one is 130 syntactic levels (a constructor, or the kind or bare name at the end of a path), not 129: the most that a valid expression has is the 64 levels of OT-CAT-053 with a `nullable` around each and around the kind. The rule text states the unit, and the number corrects the 129 stated in C21. Issue 114, point P130.
- Evidence: `spec/catalog.md` OT-CAT-022 and OT-CAT-053; `src/OpenTransport.Validation/Catalog/TypeExpression.cs` (`MAX_PARSE_DEPTH`); `conformance/catalog/type-nesting-at-the-limit.catalog.json` and the refusals `type-nesting-too-deep.sixty-five-levels-in-130-syntactic-levels`, `type-nesting-too-deep.one-over-130-syntactic-levels`, `type-nesting-too-deep.opened-130-levels-and-never-closed` and `invalid-type-expression.opened-129-levels-and-never-closed`.

### C28. A floor for the automatic refresh, a backoff for the reconnect and the reading of a close with no reason (OT-SES-265, OT-SES-960, OT-SES-242)

- Date: 2026-12-14
- Owner instruction: the maintainer allowed spec rule changes for this version (relayed by the Orchestrator, 2026-12-14; the relay gives the permission, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes. (1) A client that refreshes by itself sends no automatic `REFRESH` sooner than 10 s after `AUTHENTICATED` (the first) or after the previous `REFRESH` answered with `REFRESHED` (the others): a peer that sends tiny lifetimes can no longer drive the token source of the client at the rate of a round trip. A new rule, OT-SES-265; a client that reconnects by itself waits 5 s, 10 s, 20 s, 40 s, 60 s after attempts that did not lead to a session of 60 s (OT-SES-960). Point P131. (2) A code of the table with a reason that is not its name is `protocol-violation`, as the language clients already read it; the WebTransport close with code 0 and an empty reason and the WebSocket close with 1000 and an empty reason are not `done` closes and are reported `going-away`, as a session that ends with no code (OT-SES-242). Point P132.
- Evidence: `spec/session.md` OT-SES-265, 242, 241, 240, 224, 258 and 960; scenarios `client-refresh-floor-after-a-short-lifetime`, `client-refresh-floor-after-a-short-first-lifetime`, `client-refresh-backoff-after-a-refusal-is-not-the-floor` (`refresh.json`), `client-reads-a-close-with-no-reason-as-going-away`, `client-reads-a-done-close`, `client-reads-a-close-whose-reason-is-not-its-name` and `client-reads-a-code-outside-the-table` (`session.json`); the `close-without-reason`, `close-with-wrong-reason` and `close-with-unknown-code` network steps of `scenarios.schema.json` and the README.

### C29. The charge of a message comes before the decoding and the judging of its value (OT-SES-353, OT-SES-354, OT-SES-341, OT-SES-106)

- Date: 2026-12-15
- Owner instruction: the maintainer allowed spec rule changes for this version and ruled that a finding is fixed and not parked as an open point (relayed by the Orchestrator, 2026-12-15; the relay gives the permission and the rule, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes. A server charges every request `MESSAGE` that it decodes to the per-session byte budget (payload plus 64 bytes for each value, counted by a walk of the token stream that builds nothing and keeps no state per level) from the bytes, before the value is decoded and judged: a message whose charge passes the budget closes the session `overloaded` whether or not its value would be refused, a value deeper than 64 levels included; one that fits and is refused is released before the `PROBLEM` is queued. It covers the unary and server-stream request, the duplex message and the client stream, kept or not (the first draft covered only the kept messages of a client stream). A map entry counts two values (the key and the value). A new rule, OT-SES-354. Issue 118, point P133.
- Evidence: `spec/session.md` OT-SES-353, 354, 341 and 106; scenarios `client-stream-refused-message-over-the-budget-closes-overloaded`, `client-stream-refused-message-within-the-budget-is-answered`, `unary-request-over-the-budget-closes-overloaded`, `unary-request-within-the-budget-is-answered`, `duplex-message-over-the-budget-closes-overloaded` (`conformance/scenarios/operations.json`) and `message-of-millions-of-values-closes-overloaded` (`limits.json`); `conformance/session/message-values.json` and its schema; `tools/VectorGen/MessageValues.cs` and `tools/VectorGen.Tests/MessageValueVectorTests.cs`.

### C30. A client that refuses a frame on a stream that is already over (OT-SES-342, OT-SES-401, OT-SES-403, OT-SES-412)

- Date: 2026-12-15
- Owner instruction: the maintainer allowed spec rule changes for this version (relayed by the Orchestrator, 2026-12-15; the relay gives the permission, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes. OT-SES-342 says that a stream that is already over (the refused frame is the terminal frame of the server direction and the client's own terminal frame has started to be written) has nothing to reset: the client reports the call failed and need write nothing; on the WebSocket a `RESET` that a library writes for it is dropped (OT-SES-922); a conformance runner accepts it and requires none. OT-SES-401, OT-SES-403 and OT-SES-412 say the reset is for a stream that is not over. The scenario `ws-client-reset-after-the-terminal-frame-holds-no-id` named in C26 is withdrawn (it required the `RESET` of an over stream) and four scenarios lose their required `RESET` step; the case it meant to test is covered by `ws-client-reset-after-the-terminal-frame-of-an-open-record-holds-no-id`. Issue 119, point P134. (Amended 2026-12-18, C31: point P134 flipped from option (b) to strict option (c), `MUST NOT`; a conformance runner fails on an unlisted client reset for an already-over stream.)
- Evidence: `spec/session.md` OT-SES-342, 401, 403 and 412; `conformance/scenarios/websocket.json`, `operations.json` and `framing.json`; the README rule for a runner.

### C31. Point P134 flipped to strict MUST NOT (OT-SES-342)

- Date: 2026-12-18
- Owner instruction: Owner decision Q7 (option A, 2026-12-18): flip point P134 from option (b) (C30) to option (c) (`MUST NOT`) (relayed, 2026-12-18; the relay gives the decision, not a longer sentence to quote), under the instruction quoted under C20. `lockVersion` stays 15.
- Change: no decision of this lock changes; amends C30. Under OT-SES-342 and OT-SES-333, the client direction has ended on the WebSocket once its terminal frame has started to be written (OT-SES-920), and on WebTransport once its terminal frame and FIN have been handed to the transport for sending (without waiting for peer acknowledgement, matching OT-SES-223 and OT-SES-920). A refused frame counts as the server direction's terminal frame only when it passed the framing checks of OT-SES-106 through its full payload bytes (`END` or `PROBLEM`, shortest `length`, fixed length 0 for `END`, within the size limit, and full payload bytes received; refusals include, for example, OT-SES-320, `protocol.md` section 4 decoding, OT-SES-401, OT-SES-412, and record-hub completion rules OT-SES-700 and OT-SES-704). Framing-layer refusals (`unknown-frame`, `frame-order` for a transport-disallowed frame type, `non-shortest`, `frame-length`, `frame-too-large`, `under-read`), non-terminal frames, and FIN without a terminal frame (`missing-end`, OT-SES-331) do not end the server direction: on the WebSocket, message-level faults of OT-SES-900 still close the session `protocol-violation` and other refusals reset the stream. When refusing a well-framed terminal frame, the server direction has ended on the WebSocket when that frame is read, and on WebTransport only if the server's FIN has already been received alongside or with that frame (OT-SES-330). On WebTransport, the client checks any already-received or buffered FIN without blocking and MUST NOT block waiting for a FIN that has not arrived; when the stream is not over, `RESET_STREAM` MUST be sent when the client's send direction is open and MUST NOT be sent when it already ended; when the server direction has not ended, `STOP_SENDING` MUST be sent in `Recv` or `Size Known`, whereas once the QUIC receive stream is in `Data Recvd` or `Data Read` (FIN and all preceding bytes already received) for any unended server direction refused in that state (such as `under-read`, `missing-end` of OT-SES-331, a framing-layer fault accompanied by FIN, or a refused non-terminal frame accompanied by FIN), RFC 9000 section 3.5 treats `STOP_SENDING` as unnecessary, so a conforming implementation MAY omit wire `STOP_SENDING` (and request a local read-abort if applicable; if emitted, it MUST carry the refusal's reset code). When both directions have ended, there is nothing to reset and the client MUST NOT write a `RESET` (or, on WebTransport, send `RESET_STREAM` or `STOP_SENDING`, OT-SES-500); it reports the call failed with the reason and writes nothing. A library that writes such a reset is non-conforming. OT-SES-922 is unchanged: a receiver on the WebSocket still drops a late `RESET` for an already-over stream because, for example, a client `cancel` or an earlier reset can race the end of a call on the wire (`ws-reset-after-the-end-of-the-call-is-dropped`). OT-SES-401, OT-SES-403 and OT-SES-412 say the client writes no reset when the stream is already over (OT-SES-403 mirrors OT-SES-342 for `too-large`, WebSocket OT-SES-900, and WebTransport `Data Recvd` / `Data Read`). OT-SES-500 carries the symmetric RFC 9000 section 3.5 `Data Recvd` / `Data Read` rule for either side on WebTransport, and OT-SES-332 and OT-SES-340 reference `per OT-SES-500` for their resets and `STOP_SENDING` frames. In `conformance/scenarios/README.md` and `scenarios.schema.json`, a WebTransport terminal frame step (`end`, or `problem` from the server on an operation stream, not `problem` on stream 0 per OT-SES-251 and not a client-sent `problem` per OT-SES-330) is written by the runner in a single write with the stream FIN bit set on that write, and when sent by the side under test the runner expects FIN and waits for it before advancing; the runner fails on an unlisted client reset for an already-over stream or on a reset for an already-ended direction of a WebTransport `reset` or `stopSending` step (while neither requiring nor forbidding wire `STOP_SENDING` in `Data Recvd` or `Data Read` without a protocol terminal frame, requiring any emitted `STOP_SENDING` to carry the step's code, and not hanging in the combined case such as `fin-without-end-from-server`); the runner drains pending inbound frames and, on WebTransport (where streams are unordered, OT-SES-350), separately verifies stream 1's own clean closure for each already-ended direction in both already-over scenarios and half-open WebTransport `reset`/`stopSending` scenarios; and `OT-SES-106` is removed from "Rules without a scenario". `limits.json::response-over-client-limit` is split into transport-filtered steps (`repeatPayload: 4194305` on WebSocket) so WebSocket does not trip `OT-SES-900` truncation. The four scenarios that dropped their `RESET` step in C30 (`client-reads-a-local-problem-on-a-call`, `unary-response-without-message`, `client-refuses-unknown-status`, `client-refuses-a-problem-with-a-status-outside-the-table`, each followed by a stream-2 call) are now strict, paired with two WebTransport half-open counter-scenarios (`wt-client-resets-half-open-record-on-refused-problem`, `wt-client-stops-sending-on-refused-problem-without-fin`) and two framing-layer counter-scenarios (`client-resets-malformed-end-after-client-end`, `client-resets-oversized-problem-after-client-end`). Issue 119, point P134.
- Evidence: `spec/session.md` OT-SES-332, 340, 342, 401, 403, 412 and 500; `conformance/scenarios/README.md`; `conformance/scenarios/scenarios.schema.json`; `conformance/scenarios/framing.json` (including `fin-without-end-from-server`, `client-resets-malformed-end-after-client-end` and `client-resets-oversized-problem-after-client-end`), `operations.json` (including `wt-client-resets-half-open-record-on-refused-problem` and `wt-client-stops-sending-on-refused-problem-without-fin`) and `limits.json` (`response-over-client-limit`); `docs/design/generator-requirements.md`; `docs/design/s0-open-points.md` (P134).

### C32. Unified roles model: null is anonymous, empty denies all

- Date: 2026-12-18
- Owner instruction: Owner decisions Q-A1 to Q-A3 (2026-12-18, relayed): "It's either anonymous (roles = null) or has to have at least one role or no one can access." Under Q-A1, OpenID Connect and pre-sign-in HTTP endpoints stay outside OpenTransport (the final sentence of OT-CAT-120 excluding routes that are not catalog operations remains unchanged). Under Q-A2 and Q-A3, `security.roles` replaces `security.anonymous` with a single three-state model.
- Change: `lockVersion` 15 to 16; amends C14 and supersedes point P58 with point P135. Catalog `format` stays `"1.0"`. The wire of frames and values does not change.
  - **Three-state `security.roles` (OT-CAT-120, OT-CAT-121, OT-SES-226, 253, 312, 316, 612, 803, 830):**
    - `roles: null` (operation only; since C35 also a hub or a service of format `1.1`): anonymous. Overrides any parent `security`, so `anonymous-with-roles` is removed completely (catalog closed code count moves from 93 to 92; rule count stays 41). Callable without a principal when the host enables `allowAnonymous` (which gates only `AUTHENTICATE` with a null token, and does not block unauthenticated REST requests without an `Authorization` header) or on REST with no `Authorization` header, and callable by any authenticated principal (even one holding no roles, and even when the server refuses anonymous sessions). Any `Authorization` header present on REST is still judged (OT-SES-830). OT-SES-312 does not apply, so an open anonymous `server-stream` or `duplex` survives refresh re-judge (OT-SES-253). `anonymous-on-push` and `anonymous-on-record` remain at `<operation>/security/roles`.
    - `roles: [r1, ...]` (`count >= 1`): authenticated caller holding at least one listed role, matched ordinally by exact UTF-8 bytes. Missing credentials are 401 `unauthenticated`; lacking every listed role is 403 `forbidden`.
    - `roles: []` (empty array, or omitted `service.security`): fail-closed deny-all. Unauthenticated callers receive 401 `unauthenticated` before OT-SES-312 runs (OT-SES-316 on sessions, OT-SES-803 step 4 / OT-SES-830 on REST); authenticated callers receive 403 `forbidden` (OT-SES-312, since no principal holds a role in an empty set). A hub's effective `security.roles` (used for its client channel, OT-SES-612) is never `null` (since C35: never where there is a client channel, because a hub with `roles: null` declares no `push`), and `[]` denies all authenticated callers with 403 (an anonymous session is 401 `unauthenticated` at OT-SES-316 before OT-SES-312 runs).
  - **Nearest-wins inheritance and ordering:** an operation inherits its hub's `security.roles`, else its service's, else `[]`. OT-CAT-122 applies `roles-order` whenever `security.roles` is an array on a service, a hub or an operation (skipping `null`). Under OT-CAT-100, service, hub and operation `security` are compared as a JSON value as written, not as resolved effective roles, so omitted `security`, `{"roles": []}` and `{"roles": null}` are three distinct values.
  - **Operation-only `roles: null` (Variant 2):** `null` is permitted only in `$defs/operationSecurity` (`type: ["array", "null"]`), never in `$defs/security` (services and hubs keep `type: "array"`). This preserves C14/P58's guard against accidentally exposing a newly added operation and keeps every hub client channel gated by schema. Alternative rejected: allowing `roles: null` on hubs and services, which would silently expose future operations and require deciding whether a hub client channel could be anonymous. (Amended 2026-12-29, C35: a hub or a service of format `1.1` may have `roles: null`.)
  - **`service.security` omission default (`[]`):** omitting `service.security` remains schema-valid and defaults to `[]` (deny-all) rather than requiring every service to write `"security": { "roles": [] }`. Alternative rejected: making `service.security` required on every service (would add boilerplate and reject existing minimal service fixtures without changing semantics) or treating absence as "any authenticated caller" (explicitly rejected by the owner's ruling).
  - **OpenAPI 3-state projection (`spec/session.md` section 10.7):** `roles: null` emits `security: []` with no `x-roles`; non-empty `roles: ["..."]` emits `security: [{"bearer": []}]` with `x-roles: ["..."]`; empty `roles: []` emits `security: [{"bearer": []}]` with `x-roles: []` (explicitly distinguishing catalog deny-all `roles: []` from OpenAPI anonymous `security: []`).
- Evidence: `spec/catalog.schema.json` and `src/OpenTransport.Validation/Schemas/catalog.schema.json` (byte-identical); `spec/catalog.md` (OT-CAT-100, 120, 121, 122, sections 12 and 13); `spec/session.md` (OT-SES-226, 253, 312, 316, 612, 803, 830, sections 10.7 and 14); `src/OpenTransport.Validation/Catalog/ServiceRules.cs`; `conformance/catalog/anonymous.catalog.json`, `refusals.json` (456 cases), and `pairs.json` (`drift.anonymous-marker-added`, `drift.operation-roles-empty-to-null`, `drift.service-omitted-to-empty-roles`); `conformance/scenarios/session.catalog.json` (`Audit`, `Announce`, `Feed`, and `Locked` operations), `operations.json` (`empty-roles-denies-all`, `empty-roles-unauthenticated`, `operation-role-override-forbidden`, `operation-role-override-allowed`, `zero-role-principal-calls-null-roles-operation`), `refresh.json` (`refresh-demotes-ends-stream`, `refresh-demotes-keeps-null-roles-stream`), `rest.json` (`rest-empty-roles-denies-all`), `hubs.json` (`client-channel-empty-roles-forbidden`, `client-channel-empty-roles-unauthenticated`), and `session.json`; `docs/design/s0-open-points.md` (P58, P135), `generator-requirements.md`, and `session-protocol.md`; `tools/CatalogCheck.Tests` and `tools/OpenTransport.Validation.Tests`.

### C33. Catalog format 1.1: a type is identified by namespace and name, and Dart identifiers are escaped

- Date: 2026-12-26
- Owner instruction: two owner rulings comments on issue 127, both dated 2026-12-26 (relayed; the relay gives the decisions, not sentences to quote).
  - The [first rulings comment](https://github.com/Objective-Holdings-Inc/OpenTransport/issues/127#issuecomment-8100540585) numbers its rulings Q2, Q3, Q4 and Q9. Its Q9 stands: a producer upgraded to `1.1` always writes `"format": "1.1"`.
  - The [superseding rulings comment](https://github.com/Objective-Holdings-Inc/OpenTransport/issues/127#issuecomment-8109436194) rescopes this change and numbers nothing:
    - Namespaces and no arity overloading, which replaces the earlier Q3 and Q4: a type is identified by `(namespace, name)`; the same pair with other type parameters is `duplicate-type-name` in one catalog and `merge-type-conflict` between fragments.
    - OpenAPI component names: format `1.1` always includes the namespace (`Contracts.Items.Item`, `Contracts.Queries.Page_Contracts.Items.Item`); `Problem` and `ProblemError` stay bare; `1.0` is unchanged.
    - Client layout in every language: the DTOs are one library or package whose paths reproduce the catalog namespaces, and there is one client per service (superseding rulings comment). Per the body of issue 127 (contract item 6), in Dart format `1.1` the DTO files are under namespace paths with one barrel per namespace and no barrel of all DTOs, and clients import with sorted aliases; the barrel of format `1.0` is unchanged.
    - Dart escaping, which reaffirms the earlier Q2: a trailing `$` at all four identifier positions, `wireValue` and `wireName` on enum and flags constants included, with the `dart analyze --fatal-infos` prototype proof recorded here.
    - C# generator namespace isolation: in format `1.1` a C# generator writes every catalog type, `System.*` and `OpenTransport.*` reference with `global::`, as Dart uses sorted import aliases, so that no namespace segment shadows a framework or sibling namespace.
- Prototype proof (OT-CAT-098):
  - Dart SDK: `Dart SDK version: 3.14.0 (stable) (Wed Nov 4 16:28:39 2026 -0800) on "linux_x64"`.
  - Scope: a standalone 2,510-line Dart package (`environment: { sdk: ^3.0.0 }`) generated from `conformance/catalog/dart-identifiers.json`, exercising every unique escaped identifier at all four positions: `enum` (49 constants on an `enum implements WireEnum`, including `wireValue$`, `wireName$`, `name$`, `values$`, `index$`, `hashCode$`, `toString$`, `runtimeType$` and `noSuchMethod$`, and `static const` flags constants), `member` (40 fields and named constructor parameters with `${...}` interpolation), `operation` (40 async methods) and `parameter` (40 named parameters with `${...}` interpolation).
  - Command and result: `dart analyze --fatal-infos .` gave `No issues found!` (exit 0).
- Change: the catalog `format` gains minor 1 (`"1.1"`). No decision of this lock changes, `lockVersion` stays `16`, and no byte of any wire changes.
  - A reader judges a catalog by the rules of the minor it states: the rules of `1.0` are retained (OT-CAT-002).
  - In `1.1` every type entry has a `namespace`, every reference is the qualified name, and a type is found by namespace and name (OT-CAT-097, and OT-CAT-010, 050, 090, 096, 100). A release that moves `1.0` to `1.1` and changes nothing else is no drift.
  - In `1.1` a Dart identifier that is a reserved word, a lower-case core type, or, for an enum or flags constant, one of the enum member names of OT-CAT-098, takes a trailing `$` instead of being refused (OT-CAT-092, 093). Point P43 is decided.
  - The closed code list of section 12 does not change (92), and the rule count moves from 41 to 43.
- Evidence: `spec/catalog.md`; `spec/catalog.schema.json` and `src/OpenTransport.Validation/Schemas/catalog.schema.json` (byte-identical); `src/OpenTransport.Validation/Catalog/` and `Merge/MergedDocumentRules.cs`; `conformance/catalog/namespaces.catalog.json`, `dart-escapes.catalog.json`, `dart-identifiers.json` (186 cases), `derived-names.json`, `refusals.json` (497 cases) and `pairs.json` (79 cases); `tools/CatalogCheck` and `tools/CatalogCheck.Tests`; `docs/design/generator-requirements.md`; `docs/design/s0-open-points.md` (P43).

### C34. Catalog format 1.1: streamed file upload and download on every transport

- Date: 2026-12-26
- Owner instruction: "yes, and not only REST has to support this. OpenTransport has to support file uploading and downloading." (2026-12-26, relayed, issue 126), and the owner rulings of 2026-12-26 on it (relayed): `security.roles: null` stays the only anonymous marker; a REST `POST` `file-download` has a `request` body; active media types are refused on `file-download`; the file limits and the closed list of `file-*` refusal details; an authenticated REST download is aborted at token expiry plus the session grace; an anonymous token-gated download link carries its token as a path parameter.
- Change: decision D22 is added and `lockVersion` moves from 16 to 17. No existing frame, value or catalog of format `1.0` changes.
  - Catalog `1.1` adds the shapes `file-download` and `file-upload` and the operation key `file` (OT-CAT-065 to 069). A `1.0` catalog that uses either is refused.
  - The session protocol adds the built-in union `FilePart` (OT-SES-113) and OT-SES-323 to 328; REST adds OT-SES-813, 821 to 823 and 834; section 14 adds OT-SES-970.
  - The closed catalog code list moves from 92 to 96 (`media-types-order`, `active-media-type`, `file-limit-range`, `file-count-range`), and the rule count from 43 to 48.
  - Active media types: the scope of issue 126 names "active web/XSS types such as `text/html`, `application/xhtml+xml`, `image/svg+xml`, `application/javascript`, and `text/javascript`", and the owner ruling on it (relayed) reads "always refuse `text/html`, `application/xhtml+xml`, `image/svg+xml`, `application/javascript`, and `text/javascript` on `file-download` regardless of `disposition`, plus refuse generic XML media types". The closed list of OT-CAT-067 closes that category of browser-executable types: 23 types and every `+xml` subtype, which are HTML, SVG and XML, `text/xsl`, `multipart/x-mixed-replace` and all 16 JavaScript MIME types of the WHATWG MIME Sniffing Standard section 4.6.
- Evidence: `spec/catalog.md`, `spec/session.md`, `spec/protocol.md`; the two copies of `catalog.schema.json`; `src/OpenTransport.Validation/Catalog/`; `tools/VectorGen` and `vectors/session.json`; `conformance/catalog/files.catalog.json`, `refusals.json` (556 cases) and `pairs.json` (83 cases); `conformance/scenarios/`; `tools/CatalogCheck.Tests`; `docs/design/s0-open-points.md` (P58, P135, P136).

### C35. A hub with null roles is anonymous

- Date: 2026-12-29
- Owner instruction: "hubs/hub operations with null roles are anonymous, 'like everywhere else' (spec OT-CAT-120 changes; drop the explicit IsAnonymous)." (2026-12-29, relayed).
- Further owner instructions, 2026-12-29 (relayed). A service may have null roles: "yes. But it's an affirmative set. you MUST fill in a value, including null, it isn't \"default null\"." A hub with null roles that declares a `push`, and a record hub with null roles, are refused. Where nothing states roles, it is a build error: nothing becomes public by omission.
- Change: `lockVersion` 17 to 18; amends C32 (its operation-only `roles: null` and its omitted-service default), point P141. The wire of frames and values does not change.
  - A hub or a service of format `1.1` may carry `security: { "roles": null }` (OT-CAT-120). An operation under it that has no `security` of its own or nearer inherits `null` and is anonymous (OT-CAT-121). Under OT-CAT-002 a `1.0` catalog keeps the findings it had, so there `roles: null` on a hub or a service stays `schema`.
  - In format `1.1`, an operation or a client channel whose roles are stated nowhere is refused (`roles-missing`, OT-CAT-121). A `1.0` catalog keeps the deny-all default. A generator reports a build error where the contract states roles nowhere, whatever format it writes.
  - A hub whose effective roles are `null` declares no `push` and is no record hub.
  - The explicit mark that the instruction drops is the `IsAnonymous` member of the OpenEndpoints contract. The catalog has had no separate mark since C32. A generator writes `null` where the contract states null roles (`docs/design/generator-requirements.md`).
  - No committed catalog becomes public: every catalog with `roles: null` on a hub or a service was refused before.
  - An operation that a minor adds where it would inherit `null` from an already released hub or service states its own roles: the drift guard reports `roles-missing` (OT-CAT-100; owner decision 2026-12-29, relayed, Q6 of P141).
  - The closed catalog code list moves from 96 to 97 (`roles-missing`); the rule count (48) does not change. `anonymous-on-push` and `anonymous-on-record` are also reported at the hub.
- Evidence: `spec/catalog.md` (8, 8.2, OT-CAT-100, 120, 121, section 13); `spec/session.md` (OT-SES-226, 316, 612, section 14); the two copies of `catalog.schema.json`; `src/OpenTransport.Validation/Catalog/ServiceRules.cs`; `conformance/catalog/anonymous-hub.catalog.json`, `refusals.json` (572 cases) and `pairs.json` (94 cases); `conformance/scenarios/session.catalog.json` (hub `lounge`), `session.json` (`anonymous-hub`, `anonymous-hub-streams`), `operations.json` (`zero-role-principal-calls-anonymous-hub`), `refresh.json` (`refresh-demotes-keeps-inherited-null-roles-stream`) and `rest.json` (`rest-anonymous-service`, `rest-anonymous-hub`, `rest-anonymous-hub-server-stream`, `rest-anonymous-hub-refused-token`); `tools/CatalogCheck.Tests`; `docs/design/s0-open-points.md` (P141).

### C36. Raw file bytes on a session, one REST upload form per operation

- Date: 2026-12-31
- Owner instructions, 2026-12-31 (relayed): "the stream should be a stream in .net that is transpart whatever the backend is doing no matter the protocol"; "You don’t need contentlength. If available the steam will have a length. And you should allow many files as a collection like rest and allow other properties too."; "They should be able to do a body with properties and a file or a collection of files."; "Accept multipart but always optimize client and server definitions based on how it's setup so that it always is fastest path possible."; "all of the chunking etc. should be hidden, but we should be optimizing in every case automaticallyl." Relayed without a sentence to quote: raw bytes on sessions instead of base64, the client library does not close the caller's upload stream, a bounded window may be in flight when send buffering is off, the names `file` and `files` stay refused as path parameters of an upload, and no implementer ever meets multipart. Owner answers to the draft, 2026-12-31 (relayed): `filename*` in a part is refused (strict RFC 7578) and an unquoted `filename` stays refused; `maxFiles` 1 is one file, else a collection; the part names `request`, `file` and `files` are approved; an anonymous upload keeps a minimum rate, by default 240 bytes in a second after 5 s, that an operation can override (`MinimumUploadRate`, `MinimumUploadRateAfter`) and nothing turns off (the time of `MinimumUploadRateAfter` is at most 60 s, and a larger value is refused before serving), measured over a fixed window of the last 20 s and first judged at 5 s, so that a fast start is no credit; the in-flight window starts at 131,072 bytes and may grow as the connection allows; the limits and refusals added at the review stay; `filename*` stays in the HTTP header fields of a raw upload and a download (RFC 6266) and is refused only in a part; a literal `%22` in the name of a part is read back as a quotation mark; and any byte of a file in a REST upload is progress.
- Change: `lockVersion` 18 to 19; amends D22, point P144. Catalog `format` stays `"1.1"`, and no key, code or rule count of the catalog changes.
  - The frame type `15` `DATA` is added (OT-SES-114). It carries the bytes of a file on every session, in place of the case `chunk` of `FilePart`. One case is no union, so the `head` is the object `FileHead` (OT-SES-113) and has no tag.
  - A REST upload is no frames body any more: it is the raw file or `multipart/form-data` (OT-SES-814 to 816).
  - Added at the review of the draft and accepted by the owner (point P144): the fixed limits of a multipart body, the refusal of encodings and of repeated part headers (OT-SES-814, 816), and the window that starts at 131,072 bytes (OT-SES-335).
  - Decided by the owner on 2026-12-31 (relayed): a `filename` parameter on the `request` part of a multipart upload is ignored (OT-SES-816); and file-transfer refusals carry specific `detail` codes for 400 `invalid-data` and 413 `payload-too-large` (OT-SES-113, 114, 325, 343, 815, 816; HTTP status alignment is tracked in issue #157 and moving reason codes out of RFC 9457 `detail` in issue #158).
  - OT-SES-336 is added (the minimum rate of an anonymous upload), beside the no-progress timeout.
  - OT-SES-335 is added (the source of an upload). The limits, the no-progress timeout and the send-buffering default of point P143, and the end of a transfer at the token's expiry, do not change.
- Evidence: `spec/session.md`, `spec/catalog.md` (7.1); `tools/VectorGen` and `vectors/session.json`; `conformance/scenarios/`; `docs/design/generator-requirements.md`; `docs/design/s0-open-points.md` (P144).

### C37. One default and one setting for every limit

- Date: 2026-12-31
- Owner instruction, 2026-12-31 (relayed): "The defaults should be identiical for webtransport, websocket and rest across the board and settings should be for all 3 with overrides allowed on each but not necessary because it should just behave identically." The further owner decisions are in point P146.
- Change: `lockVersion` 19 to 20, point P146. Session rules only: no decision of this lock, frame, value or vector changes. It replaces these statements of earlier records, which stay as history:
  - C16 (P80): the validation of `AUTHENTICATE` is no longer bounded by the handshake budget with no option, but by `credentialValidationDeadline`, 10 s from the call of the validator (OT-SES-227). The scenario `handshake-validation-deadline-is-the-handshake-budget` is now `handshake-validation-deadline-counts-from-the-validator`.
  - C22 (P105): a frame written to the WebSocket and not taken for 30 s no longer aborts the transport at 30 s; a server now waits 60 s (`fileNoProgressTimeout` or `messageWriteDeadline`), whatever pings come (OT-SES-943).
  - C22 (P106): any byte received restarts the silence timer, not only a whole message, a ping or a pong (OT-SES-940). A message that is not whole is bounded by the minimum rate and then by one `idleTimeout`. `ws-partial-open-is-reset-and-then-ends-the-session` takes the place of `ws-partial-message-is-no-activity`.
  - C36 (P144): the minimum upload rate holds for an upload with a token too, and for every started frame and REST request body (OT-SES-336, OT-SES-510).
- Evidence: `spec/session.md` (OT-SES-510, 940, 943, 946, 947, 952, section 12); `conformance/scenarios/`; `docs/design/s0-open-points.md` (P146).
