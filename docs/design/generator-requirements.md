# Generator requirements (OT-WIRE-407 and OT-WIRE-408)

Status: binding contract for every generator built from the catalog, the slot table or an OpenAPI
document (the .NET generator, the Dart generator and the adopters' generators). The rules are in
`spec/protocol.md` section 4.8; the design lock decisions are D20 (strong types) and D21 (immutable
DTOs). A rule about generated code is not a property of a value on the wire, so no vector file holds
it. `conformance/scenarios` holds transport scenarios only, so this file is the place where the
generator requirements are written down until a scenario format for generators exists. The checks
that can run at the spec level are in `tools/SlotsCheck` (the language columns of `spec/slots.json`
and the text of the rules); the checks on generated code are tests of each generator, listed below.

Each generator keeps a test suite that generates code from a fixture catalog (`conformance/catalog/objects.catalog.json`, the catalog form of `vectors/fixture.opentransport.json`, and
`conformance/catalog/rich.catalog.json` (which holds a uuid in every position that OT-WIRE-407 names: `tools/CatalogCheck.Tests` asserts them, point P89) have a uuid member, a uuid-keyed map, a list, a closed generic
and a union) and asserts every line below on the generated code or on the types it builds. A line
that fails is a defect of the generator, never a reason to relax the line.

## OT-WIRE-407

A uuid is a strong type in every generated client. The generator test suites assert it.

- The generated code has no string-typed uuid: not as a member, a parameter, a return value, a list
  element, a map key or a map value, and not inside a closed generic, a union case, a nullable or a
  nested collection.
- The type is the one the `uuid` row of `spec/slots.json` names for the language: `System.Guid` in
  C#, `UuidValue` of `package:uuid` in Dart. The Java, Rust and TypeScript generators use their
  rows (`java.util.UUID`, a `Uuid` wrapper over the 16 bytes, a branded `Uuid`).
- The reader of the generated client parses the JSON, path or query text at the boundary with the
  grammar of OT-WIRE-405 and refuses every other spelling (`non-canonical-text`): uppercase hex,
  braces, no hyphens, a `urn:uuid:` prefix, misplaced hyphens, a non-hex character, 35 and 37
  characters, an escape. It never maps one to null or a default. Every refused spelling of
  `vectors/wire.json` (the `uuid.refuse.*` and `map.refuse.uuid-key-*` cases) is a test of the
  generated reader.
- A map key of the kind `uuid` is the strong type too (`IReadOnlyDictionary<System.Guid, V>`,
  `Map<UuidValue, V>`), and the generator refuses a map key of any other kind than `string` or
  `uuid` at generation time (`invalid-map-key`, OT-WIRE-514,
  `vectors/generator-diagnostics.json`).
- The writer writes the canonical lowercase text from the 16 bytes (OT-WIRE-405) and the ext of
  OT-WIRE-404, however the value was built.

## OT-WIRE-408

Generated DTOs are immutable. The generator test suites assert it.

- A generated DTO has no public setter and no mutable field. In C# every property is init-only
  (`init`), the type is a `sealed record` (a `record` where inheritance needs it), and every member is
  `required`, a nullable one included (design lock D21, OT-WIRE-551: the catalog has no optional member and a
  value has no default, so a value cannot be built without saying each member; the catalog has no `required`
  flag because there is nothing to flag); there is no public field and no `set`. In Dart every field is
  `final`: there is no non-final field.
- A generated DTO has no mutable collection type: a `list` member is a read-only list or collection
  type (C#: `IReadOnlyList<T>`, or `IReadOnlyCollection<T>` where the shape needs no index) and a
  `map` member is a read-only dictionary type (C#: `IReadOnlyDictionary<K, V>`; there is no set type,
  point P30); the backing is an immutable or read-only collection. In Dart the lists and maps of a DTO
  are unmodifiable and throw when
  something tries to change them. A test mutates each collection member through every route the
  language offers (a cast to the mutable interface, `add`, `remove`, `clear`, an index assignment)
  and expects an exception or a compile error.
- A generated client never defaults on read (OT-WIRE-552). The constructor of a response, a push, a
  record or an event takes every member, a nullable member included. A request member is the same
  unless the catalog gives it a `clientDefault` (the next section). The reader of every DTO, request
  DTOs included, still refuses a missing member.
- In Dart a DTO is an immutable class with `final` fields, a `const` constructor where the members
  allow it, and `@MappableClass` of `dart_mappable`, with the methods it generates limited to
  `copyWith`, equality, `hashCode` and `toString`. Its own `toMap`, `fromMap` and JSON methods are
  not generated, because they would be a second serialization form (design lock D10): the wire
  stays the strict OpenTransport codecs. A test checks that the generated class has no such method.
- Equality of two DTOs of equal members holds, and a copy that changes one member leaves the
  original unchanged. A collection member compares by its items, not by reference.
- The values of the runtime libraries are immutable too (`System.Guid`, `UuidValue`, the wrappers
  of `spec/slots.json`); nothing in a generated DTO exposes a mutable value.
- The wire form does not change: every generated DTO round-trips through the strict codecs and
  every vector of `vectors/objects.json` holds for it.

## OT-WIRE-423 and OT-WIRE-601

What a library writes about a value and how it allocates for one are properties of code, not of a value on the wire, so
the vectors cannot hold them. The test suite of each language repository (the runtime library, not only a generator)
asserts both on its own reader and writer.

- No text a library produces or passes on about a refusal or a failure (a finding, a reason, an exception message, the
  `ToString` or `toString` of a generated DTO) holds the text of a `uri` value or a part of it, and neither does a
  log line: a test reads and writes a `uri` text that carries a marker (`https://example.com/?state=marker`), refuses
  it (too long, a bad character), makes the platform URI type fail on it where the language lets a test do that, and asserts
  that the marker is in none of those texts (OT-WIRE-423). A second test refuses the value of a `map<int32>` whose key
  holds a line feed and an escape character (value `c0`, `null-not-allowed`) and asserts that the key is in no finding,
  message or log line unescaped (OT-WIRE-007).
- A reader that is given a header that claims more than the body can hold refuses it with `under-read`
  (`map.refuse.map32-count-exceeds-body` and `map.refuse.uuid-keys-map32-count-exceeds-body`). The test of OT-WIRE-601
  is the other half, a count that passes the check: a body of 1 MiB made of `df 00 07 ff fd` (524,285 entries, which
  need 1,048,570 bytes at 2n) and a first key that is refused (`c0`, `null-not-allowed`), once with the slot `map<int32>`
  and once with `list<int32>` and `dd 00 07 ff fd` followed by a first item that is refused (`c0` in a slot that is not
  nullable). The test measures the bytes the reader allocates while it reads (the managed bytes allocated by the thread, or
  the native bytes of the allocator) and asserts that they stay below the length of the body, 1 MiB, which a reader that
  reserves room for the claimed entries (at least 4 bytes an item, about 2 MiB, for `list<int32>`; at least 8 bytes an entry, about 4 MiB, for the map) does not meet.

## The client rules of the session protocol (OT-SES-030, 031, 032, 403, 404, 705)

These are rules of generated and library client code, which scenarios reach only through the application of the client
(`conformance/scenarios/client.json`, `operations.json`, `record-hub.json`). The test suite of each language repository
asserts what the scenarios cannot.

- A problem (OT-SES-403, OT-SES-404): for each call shape the generated client has (unary, server stream before and
  after its first message, client stream, duplex, `file-download`, `file-upload`, record open and an open record), a test
  makes the server answer a `PROBLEM` with a `title`, a `detail`, two `errors` and a `type` that hold a line feed, an
  escape character, a backslash and the marker `marker-text`, and asserts that the call fails with the problem and that `status`, `type`, `title`, `detail` and `errors` are
  observable as sent. The test then reads the text of the failure (its message and its string form) and every log line the client wrote, and
  asserts that `marker-text` is in no text the client composes itself (the message and the string form of the failure), and that
  no control character, U+2028, U+2029 or Cf character of the problem is in any log line unescaped and that each backslash of the problem is written `\\` in a log line.
  A `PROBLEM` with `status` 418 (outside OT-SES-401) resets the still-open direction(s) `frame-error` (OT-SES-500) whenever the client's `END` has not started to be written (WebSocket) or `END` and `FIN` have not been handed to the transport (WebTransport), such as record open, an open record before `END`, client stream or duplex before `END`, or an early refusal of a unary or server-stream call before `END`, or when the server's `FIN` has not already been received on WebTransport; it writes no reset when both directions have ended (any shape after the client's `END`, plus `FIN` on WebTransport, with the server's `FIN` already received alongside or with the `PROBLEM`; OT-SES-342), failing the call with `range` in both cases.
- The address (OT-SES-030, OT-SES-031, OT-SES-032): the client refuses every `ws` and `http` address that is not loopback, and refuses an IPv6 literal with a zone identifier (percent-encoded, raw or empty) for every scheme (`wss`, `https`, `ws`, `http`), before a
  connection and before a lookup, and its refusal names the class of the host, or for a zone identifier the class of the fault, never the host, a token or user information. A test asserts that `wss://user:secret@[fe80::1%25eth0]/` and its raw form (`wss://user:secret@[fe80::1%eth0]/`) are refused and that neither the failure text nor its inner failure holds `secret` or `fe80`. A test asserts that `ws://[::1%25lo]/` and `http://[::1%25lo]/` are refused with the class of the zone-identifier fault, and not as a remote host. A client that allows loopback cleartext
  allows the IPv4 addresses of `127.0.0.0/8` written as four decimal octets (`127.0.0.1`, `127.255.255.254`), `::1` and its
  spellings (`0:0:0:0:0:0:0:1`), `::ffff:127.0.0.1`, `::ffff:7f00:1` and `localhost` in any ASCII case, and refuses
  `localhost.`, `foo.localhost`, `localhost.example`, `::127.0.0.1`, `128.0.0.1`, `127.0.0.1.example.com`, the numeric
  spellings `127.1`, `0x7f.0.0.1`, `0127.0.0.1` and `2130706433`, a zone identifier and user information before the host: a
  test holds it to both lists. It connects `localhost` at `127.0.0.1` or `::1` without a resolver and through no proxy (a
  test sets a proxy in the environment and a resolver that records and asserts that neither is used), and it follows no
  redirect that leaves the origin of its address (a test sends it to an origin that redirects to another host and asserts
  that it stops). A client that refuses every cleartext address needs the allow list no test and says so in its
  documentation.
- A runtime that can preempt (OT-SES-227, OT-SES-261, OT-SES-835): a test builds the server with a validator that blocks its thread
  and ignores cancellation, as `stall-validation` does not (it yields), and asserts the close `internal-error` at the
  deadline (on REST, the 500 `internal-error` of OT-SES-835), so that a runtime that runs the validator inline on its read loop fails the test.
- A client that cannot encode (OT-SES-343): a test gives a record handle a patch that the writer refuses (a member that holds
  a `uri` with a space, in a catalog that has one) and asserts that nothing is written, that the application is told, and
  that the stream stays open and takes the next patch; the scenarios of `operations.json` cover the other shapes.
- A record handle (OT-SES-705): the documentation of a generated record handle says that a paused or abandoned subscription
  holds one stream until the handle is disposed, and a test cancels a wait for the next change and asserts that the stream is
  not reset.

## The re-judge deadline with a peer that does not read (OT-SES-259)

The scenarios cannot fill the write queue of one stream without naming an implementation's queue, so the test is the
language repository's. A server test makes the handler of a live call return when it is cancelled, fills the queue of that
stream so that the terminal `PROBLEM` waits behind other frames, refuses every read of the peer, demotes the principal, and
asserts that at `rejudgeDeadline` (5 s on the test clock) the stream is reset `internal-error`, the `PROBLEM` is never
written, the control loop answers the next `REFRESH`, and a server without a bound on the write fails the test. On the
WebSocket a second test starts the write of the `PROBLEM` (the transport takes no byte, and the peer sends no ping) and asserts the frame
is finished, not abandoned, and that the session ends at the 30 s of OT-SES-943.

A server test for OT-SES-944 makes the peer read nothing, opens a record that does not exist (or a call whose handler
fails), and asserts that at `terminalWriteDeadline` (5 s on the test clock) the stream is reset `internal-error`, no
further frame is written to it, its operation slot is free (98 such streams are held at once, and after 5 s a 99th call is served, not refused for the cap) and the control loop answers a `REFRESH`; a second test makes a handler write
its own terminal `PROBLEM` with the same peer and asserts the same; a server without the bound fails both. On the
WebSocket the test asserts that a frame whose write started is finished (OT-SES-943) and the `RESET` follows it.

A server test for OT-SES-946 holds 98 calls of a server stream at once, each waiting to write a `MESSAGE` that the peer does not
take, with handlers that ignore their cancellation. It asserts that at the deadline of the operation (60 s on the test
clock) each stream is reset `timeout`, that a 99th call is then served and not refused for the cap although no handler
has returned, and that the control loop answers a `REFRESH`. A server that frees the slot only when the handler returns
fails it. The test runs on WebTransport and on the WebSocket; on the WebSocket the transport takes bytes again after the
deadline, before the 99th call.

## One unsent pong (OT-SES-940)

No step of the scenarios sees a pong, so the test is the language repository's. On the WebSocket the transport of the side
takes no byte while a frame is on the wire, and the peer sends several pings with different payloads. The test asserts that
the side goes on reading (it reads a frame that the peer sends after the pings), that it holds one pong at most, and
that after the held frame is taken it writes one pong, with the payload of the latest ping. A side that queues a pong for
each ping, or that stops reading until a pong is written, fails it.

## Client defaults (OT-CAT-110, OT-CAT-111)

A `clientDefault` is a constructor constant of a generated client. It is not a wire default and not a
default on read. The generator test suites assert the lines below. The fixture is
`conformance/catalog/client-defaults.catalog.json`. The bytes a writer produces when a caller omits the
argument are the ordinary member, so that behavior is a generator test and not a new vector. A reader
that is given a frame without the member still refuses it: the `missing-member` cases of
`vectors/objects.json`, including `ref.refuse.array-short-by-one` and `ref.refuse.empty-array`.

- A generated client never defaults on read. Response, push, record and event DTOs keep every member
  required. The reader of a request DTO also requires every member and does not substitute the constant
  for a missing one.
- Regenerating from a catalog that no longer has the key makes the member required again and drops the
  default. Nothing is inferred from a member being new, and an initializer with no marker emits no
  `clientDefault`.
- Dart (S5). The field stays `final`. When the member has `clientDefault`, its type is request-only, and
  the slot is eligible, the constructor parameter is named and is not `required`, and its default is the
  constant. The writer still writes the member, using that default when the caller omits the argument.
  Without the key the parameter is `required` and has no default. A flags member, a member a union
  declares, and a member a union case declares are not eligible in v1 (OT-CAT-110): the generator does not
  emit a default for them.
- A plain enum default is the enum member whose value equals the catalog integer, emitted as an identifier.
  Dart writes `Type.caseName` (`Color.blue` for `Draft.hue`). C# writes that member as the property
  initializer (`= Color.blue`). Neither language writes the integer, and neither pastes the member name
  into a string. The type name and the enum member name are identifiers (OT-CAT-010).
- A string default is emitted only as an escaped string literal of the target language. It is never
  interpolated into code (`$"..."`, an unescaped `$` in Dart, or concatenation of the catalog text into a
  larger snippet). C# writes a regular string literal, escaping `"` and `\`, or a verbatim literal
  (`@"..."`) with `"` doubled. Dart writes a single-quoted literal, escaping `\`, `$` and `'`, or a raw
  string when the value needs no escape that a raw string cannot express. The fixture is `Draft.literal`
  of `conformance/catalog/client-defaults.catalog.json`, whose value is `say "hi" \ $ {x} café`. A
  generator test compiles that literal and checks the parameter default equals that string.
- C# client. The property stays `required` and init-only. When the key is present the property keeps the
  initializer (`= false`, the enum member, or the escaped string). An initializer does not satisfy
  `required`, so a C# caller still passes the member. The key does not make the C# parameter optional. It
  matters for the Dart generator and for the catalog; on the C# client it only keeps the initializer the
  constant names.
- C# server (S7). A request type that carries the marker is deserialized strictly. The server reader
  does not substitute the constant for a missing member. Nothing observable changes on the wire.
- Catalog writer (S2b). The .NET marker is `ClientDefaultAttribute` in the namespace
  `OpenTransport.Serialization`, package `OpenTransport.Serialization`, written `[ClientDefault]` with no
  arguments. The constant is the member's initializer, not an attribute argument, so there is one
  source. The writer emits `clientDefault` only for a marked member whose initializer is one constant of
  an eligible slot (OT-CAT-110). A marker with no such initializer is refused and emits no key. A marker on
  a flags member, or on a member of a union or of a union case, is refused and emits no key.

## Security and anonymous operations (OT-CAT-120 to OT-CAT-122)

Catalog `security.roles` has three states (`spec/catalog.md` section 8.2, `DESIGN-LOCK.md` C32): `null` (anonymous,
on an operation and in format `1.1` on a hub or a service, overriding any parent `security`), `[]` (fail-closed deny-all; in a `1.0` catalog also the default when `service.security`
is omitted), and a non-empty array of unique roles ascending by UTF-8 bytes (authenticated caller holding at least one
listed role). Effective roles are resolved nearest-wins (operation, else hub, else service, else `[]`).

A generator that writes a catalog writes `security: { "roles": null }` on a service, a hub or an operation exactly where the
contract states that its roles are null, and needs no second mark (point P141). It never infers it from a contract that
states no roles, a public route or a name. Where the contract states roles nowhere for an operation or a client
channel, it reports a build error, whatever format it writes. It writes `roles` arrays in
ascending UTF-8 byte order on services, hubs and operations. A generator that reads a catalog reports
`anonymous-on-push` and `anonymous-on-record` at `<operation>/security/roles` and at `<hub>/security/roles` (or at `<hub>` where the hub inherits `null` from its service) (the former `anonymous-with-roles` code is
removed), reports `roles-order` for unsorted `roles` arrays on services, hubs and operations, refuses `roles: null` on a
service or a hub of format `1.0` and any legacy `anonymous` key as `schema` (`conformance/catalog/refusals.json`), reports `roles-missing` in format `1.1` (and, comparing two releases, for an added operation that would inherit, from an already released hub or service,
`null`, OT-CAT-100), and accepts
`conformance/catalog/anonymous.catalog.json` and `anonymous-hub.catalog.json`.

An OpenAPI emitter projects effective `security.roles` in three states (`spec/session.md` section 10.7):

- `roles: null` -> `security: []`, with no `x-roles`;
- `roles: ["..."]` (non-empty) -> `security: [{"bearer": []}]`, `x-roles: ["..."]`;
- `roles: []` (deny-all) -> `security: [{"bearer": []}]`, `x-roles: []` (never OpenAPI `security: []`, which means
  anonymous).

A generated client calls an anonymous operation as it calls any other, so no generated signature changes.

## Format 1.1: namespaces, client layout and Dart identifiers (OT-CAT-097, OT-CAT-098)

A generator that writes a catalog and implements format `1.1` writes `"format": "1.1"` (OT-CAT-002). A generator that
reads a catalog applies the rules of the format the catalog states.

Every generated client, in every language (change record C33):

- The DTOs are one library or package whose paths reproduce the catalog namespaces.
- There is one client per service.
- A type is found by its namespace and name, and one simple name may occur in several namespaces. An OpenAPI component
  name is the qualified name (OT-CAT-096); `Problem` and `ProblemError` stay bare.

A C# generator, for a catalog of format `1.1`:

- It MUST write every reference to a catalog type, to a `System.*` type and to an `OpenTransport.*` type with
  `global::` and the full namespace (`global::Contracts.Items.Item`, `global::System.Int128`), in DTOs, codecs and
  clients alike. It parallels the sorted import aliases of Dart: no namespace segment can then shadow a framework
  or a sibling namespace, as `Contracts.System`, `Contracts.OpenTransport`, `Contracts.Items.Contracts`, or `A.B`
  next to `B.C` otherwise would.

A Dart generator, for a catalog of format `1.1`:

- A DTO file is under the path of its namespace (`Contracts.Items.Item` is `contracts/items/item.dart`), and each
  namespace has one barrel (`contracts/items.dart`), all inside the one DTO package.
- There is no barrel of all DTOs: Dart refuses the export of two classes of one name. A client imports with the aliases
  `lib_1`, `lib_2`, and so on, over the sorted URIs.
- It writes the identifier of OT-CAT-098 (`new$`, `name$`, `int$`) at every place that declares or reads the member,
  constant, operation or parameter. The wire key and the documentation text keep the catalog name. In a generated string
  interpolation the identifier is braced (`${new$}`).

For a catalog of format `1.0` the barrel of all DTOs is unchanged. The cases of `conformance/catalog/derived-names.json`
and `dart-identifiers.json` are the vectors, and `namespaces.catalog.json` and `dart-escapes.catalog.json` are the
fixtures of format `1.1`.

## Format 1.1: file download and upload (OT-CAT-065 to OT-CAT-069)

A generator that writes a catalog and implements format `1.1` writes a file transfer as an operation with the shape
`file-download` (a `file` and no `response`) or `file-upload` (a `file`, a `response` and optionally a `request`). A
generator that reads a catalog reports `media-types-order`, `active-media-type`, `file-limit-range` and
`file-count-range` at the JSON pointers of `conformance/catalog/refusals.json`, and compares the limits as integers
(OT-CAT-068). An absent `disposition` is `attachment` (OT-CAT-069).

A generated client of these shapes:

- A `file-download` method yields the file (its `contentType`, its `fileName` and its bytes as the byte
  stream type of the language, whose length is the `contentLength` when it is known) and has no response type. It applies OT-SES-327 to what it reads.
- A `file-upload` method takes its files in the parameter `file` or `files`, so no path parameter of a `file-upload`
  has one of those names (OT-CAT-095). It sends them in the order of OT-SES-323.
  `file` is one file (`maxFiles` 1) and `files` a collection. A file is given as a stream, with its `contentType` and
  its `fileName` beside it; no length is asked for, and the client does not close the stream (OT-SES-335).
- The handler of a `file-upload` gets the `request` and the file or the collection, each file with the same members as a
  downloaded one. The stream is the same type and behaves the same on every transport. A file of a multipart upload has no
  known length: its `contentLength` is null, whatever the client knew (OT-SES-816). The documentation of a generated
  handler says so, and a handler MUST NOT rely on a length: it reads to the end of the stream.
- Frames, chunks, parts, boundaries and the form of a REST body never show in a generated or a runtime API that an
  application or an implementer of a service uses, and no setting names them. A generator writes, for each operation, the
  code of the one form that its definition fixes (OT-SES-814), so nothing is chosen at run time.
- The `head` of a file (OT-SES-113) is a protocol type: it is never a catalog type and no DTO is generated
  from the catalog for it. Whoever splits a file into chunks SHOULD write 65,536 bytes in every `DATA` but the last,
  and a runtime forwards the chunks that a handler writes as they are written, without coalescing them (OT-SES-328),
  and splits one only where it would not fit the budget (OT-SES-335).

The fixture is `conformance/catalog/files.catalog.json`, and the transport cases are the `file-download` and
`file-upload` scenarios of `conformance/scenarios`.

## Reading a catalog (spec/catalog.md)

A generator reads a catalog with a lossless integer parser, never through a double (OT-CAT-001, design lock D12).
The required test values are `Mask64.high` (9223372036854775808) and `Mask64.all` (18446744073709551615) of
`conformance/catalog/rich.catalog.json`, and the two values 9007199254740992 and 9007199254740993, which are one double
apart: a Dart generator that uses `jsonDecode` for the catalog reads the wrong constants without an error. Every generator
also reports the codes of `conformance/catalog/refusals.json` at the JSON pointers it states.

The text of a catalog is documentation and nothing else:

- `description` and `summary` become the doc comment of what they describe, one comment line per line
  feed of the text (OT-CAT-011 leaves no other character that ends a line, and none that hides one); a
  generator writes documentation nowhere but into a comment. A string `clientDefault` is the one catalog
  string written into executable code, and only as an escaped literal (the client-defaults section). What
  the comment is written in decides the escaping:
  - C# XML-escapes `&`, `<` and `>` (and `"` and `'` inside an attribute value) when it writes catalog text into
    `///` documentation. The text is not markup, so `</summary>` cannot restructure the documentation,
    `<include file='...' path='*'/>` cannot make the compiler read a file of the build machine, and a lone `<`
    or `&` cannot give CS1570 (badly formed XML), which is an error under warnings as errors.
  - Dart writes the text as it is after `///`: a Dart documentation comment is no XML.
  - Test: `Tick` of `conformance/catalog/rich.catalog.json` has a description with `<`, `>`, `&&`, `</summary>`
    and an `<include .../>` element. The generated code compiles with no warning, and the documentation of
    `Tick` holds that text, as text.
- `obsolete` is a remark and no compiler directive. C# writes the message, escaped as above, in the XML documentation
  of the member or type (a `<remarks>` element that names the replacement) and no `[Obsolete]` attribute; Dart
  writes it as a line of the doc comment and no `@Deprecated`. Why: the attribute makes the compiler warn at
  every use of the thing, and the generated code is the first user (its codecs, constructors, equality and
  mappers touch every member), so a server that marks a member obsolete would turn the build of every client
  that treats warnings as errors red, and a catalog `obsolete` changes no wire form (`catalog.md` section 4). A
  producer that wants the warning writes it in a hand-written part of its own type (point P51).
- A closed generic is emitted for every closed use the members, parents, requests and responses name, for
  every closed use that closing those leads to, and for every entry of `closedUses` (OT-CAT-004). An
  argument of a closed use is never a collection (OT-CAT-054) and never makes a `nullable` of a type
  parameter (OT-CAT-055), so a generator never has to freeze a member whose type is a type parameter.
