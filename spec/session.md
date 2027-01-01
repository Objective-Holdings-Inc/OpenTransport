<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# OpenTransport session and RPC protocol (protocol 1)

Status: normative text for sections 1, 2, 5 to 12 and 14 of `protocol.md`. The decisions, their evidence and the
alternatives are in `docs/design/session-protocol.md`; the points that wait on the owner are P56 to P80 of
`docs/design/s0-open-points.md`, and each states the default this text adopts. The conformance scenarios are in
`conformance/scenarios/`, the frame vectors in `vectors/session.json`.

The key words MUST, MUST NOT, SHOULD and MAY are to be read as described in RFC 2119 and RFC 8174 when, and only when,
they appear in capitals. Every MUST carries a conformance id `OT-SES-nnn`. A refusal names one code from the closed
lists of section 16. Examples are hex bytes (MessagePack) or JSON text.

This text frames the values of `protocol.md` section 4 and addresses the operations of `catalog.md`. It adds no wire
form: every payload is one value in the form section 4 fixes, and every operation, hub and type is the catalog's.

## 1. Terms

| Term | Meaning |
| --- | --- |
| session | one WebTransport session (or one WebSocket connection, section 11) between a client and the server of one service mount |
| stream | a bidirectional stream of a session; on the WebSocket, a stream id |
| control stream | the first stream of a session; it carries `HELLO`, `AUTHENTICATE`, `AUTHENTICATED`, `REFRESH`, `REFRESHED`, `DRAIN` and the `PROBLEM` that refuses an `AUTHENTICATE` or a `REFRESH` |
| credential | the bearer token a session authenticated with, or renewed with `REFRESH`, and its expiry (OT-SES-224) |
| operation stream | every other stream; it carries one call of one operation, or one hub's client channel |
| direction | the bytes one side sends on a stream; a stream has two |
| terminal frame | `END`, or `PROBLEM` from the server: the last frame of a direction |
| operation key | the composed path template of an operation (`catalog.md` 8.1: `join(service.pattern, hub.pattern, operation.pattern)` with its `{name}` placeholders), for example `api/notes/get/{id}` |
| client channel | the stream at the key `<hub path>/client` that carries a hub's server-to-client calls (section 8) |
| session codec | MessagePack or JSON, fixed for the session by the protocol token (section 2.3) |
| session transports | `webtransport` and `websocket`, which the catalog lists together (OT-CAT-061) |

## 2. Connection and session

### 2.1 Where a session lives

- **OT-SES-001.** A session serves exactly one service: the service whose `mount` the request path names. A client
  MUST open its WebTransport session with an extended CONNECT whose `:path` is `/` followed by the `mount`, byte for byte,
  and its WebSocket fallback with an upgrade request whose path is `/` followed by the `mount` and `-ws`. A server MUST
  refuse (404) a path that is not exactly one of these, a prefix match, another case and a trailing `/` included, and
  MUST refuse (400) a request whose target has a query string or a fragment.
- **OT-SES-002.** A client MUST carry every operation, hub and client channel of a service on its one session, and MUST
  NOT open a second session on the same mount while one is open, except while the first one drains (section 4.6). A
  client MAY hold sessions of several services at once.
- **OT-SES-003.** The session transports carry only the operations that list them, and the client channels of the
  service's hubs. An operation that lists only `rest` is not on the session (section 5.2). A `unary`, `server-stream`,
  `client-stream`, `file-download` or `file-upload` operation of a hub that lists the session pair only is carried like
  any other call of its shape (section 5.3) and has no REST route (section 10.1).
- **OT-SES-004.** A server speaks the WebTransport draft its peer speaks (design lock D3, `draft-matrix.md`). Nothing in
  this protocol depends on the draft: every rule below holds on each of them. A peer that announced a limit of one session
  per connection (the draft-13 line) holds one session on that connection; a client that needs a second service opens a
  second connection.

### 2.2 Establishing a session

A session is ready after these steps, in order:

1. the client sends the CONNECT (or the upgrade), offering the protocol tokens it speaks (2.3) and its `Origin`, if it
   is a browser;
2. the server checks the path (OT-SES-001), the offer (OT-SES-010), the `Origin` (OT-SES-012) and the credential carriers
   (OT-SES-013), and answers `200` (`101` for the upgrade) with the token it chose;
3. the client opens the control stream and writes `HELLO` and `AUTHENTICATE` (section 4);
4. the server answers `HELLO` and `AUTHENTICATED`.

The client opens its first operation stream after it has read `AUTHENTICATED`.

- **OT-SES-005.** A server MUST answer a refused CONNECT or upgrade with a status and no body: 400 for a malformed
  request (a query string, no supported protocol token, a credential carrier of OT-SES-013), 403 for an `Origin` that is
  not allowed, 404 for an unknown path, 503 when it takes no more sessions: it holds `maxSessions` sessions already (its
  session cap), or the host drains. A drain of the host is a server told to take no more sessions and to drain the ones it
  holds, as OT-SES-230 drains one session. `maxSessions` is a server option, the number of sessions the server holds at
  once, all transports together: a server that serves them through separate hosts still keeps one count. It has no
  default and no ceiling, because the right number is the host's: a server is
  built with a value of at least 1, and a construction without one, or with a smaller one, is refused before serving, as
  an option below its floor is (section 12). A session holds its slot from the accepted CONNECT or upgrade until its
  transport has ended, and the check against `maxSessions` and the taking of the slot are one atomic step, so that
  concurrent requests never pass the cap. A refused CONNECT or upgrade holds no slot. (Point P96.)

### 2.3 The protocol token

| Token | Protocol | Session codec |
| --- | --- | --- |
| `opentransport.1.msgpack` | this specification, major 1 | MessagePack (`protocol.md` 4.3) |
| `opentransport.1.json` | this specification, major 1 | JSON (`protocol.md` 4.4) |

- **OT-SES-010.** A client MUST offer one or both tokens, in its order of preference: in `WT-Available-Protocols` (a
  structured-field list of strings) on WebTransport and in `Sec-WebSocket-Protocol` on the WebSocket. A server MUST choose
  the first token of the offer that it supports and send it in `WT-Protocol` (a structured-field string) or
  `Sec-WebSocket-Protocol`. A server MUST refuse (400) a request that offers no token it supports. A client MUST close a
  session whose answer names no token or a token it did not offer (`protocol-violation`).
- **OT-SES-011.** Every payload of the session is in the chosen codec. There is no per-frame codec, no second codec in a
  session, and no default: a session has exactly one codec, the one its token names.

The protocol major is in the token. A later major is a new token; a minor of this protocol does not exist, because a
peer refuses every frame type and every field it does not know (OT-SES-104). The catalog's own version travels in
`HELLO` (section 4.2).

### 2.4 Origin and credentials at connect

- **OT-SES-012.** A server MUST check the `Origin` of a CONNECT or upgrade that carries one against its allow list (its
  own origin and the origins its deployment allows) and MUST refuse (403) any other. A request without `Origin` comes
  from a client that is not a browser and is not refused for it.
- **OT-SES-013.** Credentials travel only in `AUTHENTICATE` (section 4.3). A server MUST refuse (400) a CONNECT or upgrade
  that carries an `Authorization` header or a query string, and MUST NOT read a cookie, a client certificate or any other
  part of the request as a credential of the session. A client MUST NOT send them.

### 2.5 Streams, datagrams and keep-alive

- **OT-SES-020.** Every stream of a session MUST be a bidirectional stream the client opens. A server MUST NOT open a
  stream, and either side MUST NOT open a unidirectional stream or send a datagram on the session. A peer that receives
  any of them MUST close the session (`protocol-violation`).
- **OT-SES-021.** Liveness on WebTransport is the QUIC layer's. There is no ping frame in this protocol and no
  session-level liveness frame. On a session that has no other traffic, a server MUST send ack-eliciting traffic, a
  QUIC PING, at least every `keepAliveInterval`, so that a client that cannot send a PING itself (a browser) keeps its
  session and its path open. A QUIC PING carries no payload. `keepAliveInterval` is a server option: when it is unset
  the interval is 10 s, the minimum is 1 s, and the maximum is one third of the `idleTimeout` the server is built with
  (10 s at the default of 30 s, 20 minutes at the ceiling of one hour). A higher `idleTimeout` does not move the
  default. A configured interval below 1 s or above that third MUST be refused before serving: option
  validation fails at construction with an error, and the server does not serve. A client whose QUIC stack it controls
  SHOULD send the same traffic. The idle timeout is the server option `idleTimeout`: when it is unset the
  timeout is 30 s, the floor is 30 s, and the ceiling is one hour, the default maximum credential lifetime of section 12. The
  floor leaves the headroom of three intervals at the 10 s keep-alive default; a shorter interval does not lower the
  floor. The timeout in force on a connection is the lower of the values that the two peers advertise (RFC 9000 section
  10.1), and it is deferred by ack-eliciting packets (RFC 9000 section 10.1.2). Where the QUIC stack of a
  server exposes the idle timeout that the client advertises (the transport parameter `max_idle_timeout`), the interval
  in use on a connection MUST therefore be no more than one third of it, when that third is lower than
  `keepAliveInterval`,
  and no less than the minimum of 1 s. Where the stack does not expose it, the interval in use MUST be no more than 10 s,
  whatever higher `keepAliveInterval` is configured, which keeps a client alive that advertises 30 s or more. The
  minimum wins below 3 s, so a client that advertises about 1 s may still time out. A
  client that advertises none, or 0, has no idle timeout and lowers nothing. A configured timeout below 30 s or above one hour MUST be refused before serving, in the same way. A client
  that controls its QUIC stack uses the same floor, default and ceiling for its own idle timeout and MUST refuse any
  other value before it opens a session. If the peer stops acknowledging, the QUIC idle timeout closes the connection. A
  QUIC stack that has a limit of its own for data the peer does not acknowledge MUST be given `idleTimeout` for it, or
  the highest value the stack admits when that is lower, so that such a limit does not end a connection earlier. Where the highest value is lower, a
  connection whose data is not acknowledged ends at that value, and the implementation MUST say so in its documentation.
  The connection ends with no session close code. That end is not a session close of OT-SES-240, and an implementation
  MUST NOT invent a code for it. Each side reports it as `going-away` (OT-SES-242). Keep-alive traffic is transport
  traffic below the session layer. A QUIC PING is handled by the QUIC implementation's own flood protection; this
  protocol adds no ping-storm limit. Keep-alive traffic never counts as a `REFRESH` frame and is not activity for any
  session deadline other than the QUIC idle timeout (OT-SES-250 to OT-SES-256, and the other deadlines of section 12).
  On the WebSocket the same two options, `idleTimeout` and `keepAliveInterval`, apply as section 11.5 says.

### 2.6 Where a client connects

- **OT-SES-030.** A client takes the address of the server (the scheme, the host, the port, and the part of the path
  before the `mount`) from its caller. A catalog names no host and no port (`catalog.md` OT-CAT-001 and OT-CAT-070), so a
  client reads none from it, and a client that has no address from its caller opens no session. The conformance runners
  pass the address as `conformance/scenarios/README.md` says.
- **OT-SES-031 (cleartext).** A client MUST refuse an address whose scheme is `ws` or `http` unless its host is a loopback
  host, before it opens a connection and before it looks the host up, so that no token and no name leaves the machine
  in the clear. The host is judged after the address is parsed with the grammar of RFC 3986, and the client connects to
  the host it judged. A loopback host is an IPv4 address of `127.0.0.0/8` written as the RFC 3986 `IPv4address` (four
  decimal octets without a leading zero), the IPv6 address `::1`, an IPv6 address that is the IPv4-mapped form
  (`::ffff:`) of such an address, in any spelling of the same address (`0:0:0:0:0:0:0:1`, `::ffff:7f00:1`), or exactly the
  name `localhost` in any ASCII case. Every other host is remote: `localhost.` with a final dot, `foo.localhost`,
  `localhost.example`, the deprecated IPv4-compatible IPv6 form (`::127.0.0.1`), an IPv6 literal with a zone identifier
  (refused for every scheme by OT-SES-032),
  any other numeric spelling of an IPv4 address (`127.1`, `0x7f.0.0.1`, `0127.0.0.1`, `2130706433`: each is a name, not an
  address, under that grammar), a name that only starts like an address, and every other name. A client connects to the
  name `localhost` only at `127.0.0.1` or `::1`, without asking a resolver, and sends a cleartext connection to a loopback
  host through no proxy. The rule applies to every connection the client opens, a redirect target included: a client
  follows no redirect that leaves the origin (scheme, host and port) of its address. The refusal names the class of the
  host (remote) and never the host, a token or the user information of the address. A client MAY refuse more than this,
  up to every `ws` and `http` address. The schemes `wss` and `https` have no such rule here. (Point P100.)
- **OT-SES-032 (IPv6 zone identifier).** A client MUST refuse a server address whose host is an IPv6 literal carrying a
  zone identifier (for example `[::1%25lo]`, `[fe80::1%25eth0]`, `[fe80::1%eth0]` or an empty zone such as `[fe80::1%25]`
  or `[fe80::1%]`, whether percent-encoded or raw) for every scheme (`wss`, `https`, `ws` and `http`), before it opens a
  connection and before it looks the host up. OT-SES-032 is judged before OT-SES-031 for every scheme. RFC 3986 section
  3.2.2 gives `IP-literal` no zone identifier, and RFC 9844 obsoletes RFC 6874, which had added one to the URI syntax.
  The refusal names the class of the fault (a zone identifier or an invalid host) and never the host, a token or the
  user information of the address.

## 3. Frames

### 3.1 Layout

```text
frame   = type length payload
type    = 1 byte (section 3.2)
length  = QUIC variable-length integer (RFC 9000 section 16), the number of payload bytes
payload = length bytes
```

- **OT-SES-100.** `length` MUST be written in the shortest of the four varint forms that holds it (1 byte up to 63, 2
  bytes up to 16,383, 4 bytes up to 1,073,741,823, 8 bytes above). A reader MUST refuse a longer form (`non-shortest`):
  `40 05` for 5.
- **OT-SES-101.** A reader MUST refuse a `length` above the limit of the frame (section 12) before it reads or buffers
  the payload (`frame-too-large`). The ceiling of every frame is 16,777,216 bytes (16 MiB, OT-WIRE-602).
- **OT-SES-102.** A stream or a message that ends inside a frame (inside `type`, `length` or the payload) MUST be refused
  (`under-read`).
- **OT-SES-103.** A payload MUST be exactly what its type names: one value in the session codec for the types that carry
  one, read under every rule of `protocol.md` section 4 (bytes after the value are `trailing-bytes` on MessagePack and
  `syntax` on JSON), the raw bytes of a file for `DATA` (OT-SES-114), no bytes at all for `END` and `DRAIN`, which have `length` 0, and one byte for `RESET`. A reader
  MUST refuse another length of `END`, `DRAIN` and `RESET` (`frame-length`).
- **OT-SES-104.** A reader MUST refuse a `type` that section 3.2 does not define (`unknown-frame`). There is no
  extension type and no frame a reader skips.
- **OT-SES-106.** A reader MUST judge a frame in this order and report the first fault: the `type` (`unknown-frame`, then
  `frame-order` for a type this transport does not carry), the `length` (`under-read`, `non-shortest`), the fixed length of
  `END`, `DRAIN` and `RESET` (`frame-length`), the limit (`frame-too-large`), the payload bytes (`under-read`), and last
  the payload's value (`protocol.md` section 4; a `DATA` has none). So `12 40 00` is `non-shortest` and `12 3f` is `frame-length`, although
  neither has its payload. `vectors/session.json` holds a golden and a refusal for each. The charge of a `MESSAGE` or a `DATA`
  (OT-SES-353) is taken between the payload bytes and the value, so it comes before the refusal of the value.

### 3.2 Frame types

| Type | Name | Sender | Stream | Payload |
| --- | --- | --- | --- | --- |
| `01` | `HELLO` | both | control, first frame of each direction | `Hello` |
| `02` | `AUTHENTICATE` | client | control, after `HELLO`, once | `Authenticate` |
| `03` | `AUTHENTICATED` | server | control, after `HELLO`, once | `Authenticated` |
| `04` | `DRAIN` | server | control, at most once | none |
| `05` | `REFRESH` | client | control, after readiness, one outstanding at a time | `Refresh` |
| `06` | `REFRESHED` | server | control, the answer to an accepted `REFRESH` | `Refreshed` |
| `10` | `OPEN` | client | operation, first frame of the client direction | `Open` |
| `11` | `MESSAGE` | both | operation | a value of the operation's `request` (client) or `response` (server) |
| `12` | `END` | both | operation, terminal | none |
| `13` | `PROBLEM` | server | operation, terminal; control, the answer that refuses an `AUTHENTICATE` or a `REFRESH` | `Problem` |
| `14` | `PUSH` | server | client channel | `Push` |
| `15` | `DATA` | client on a `file-upload`, server on a `file-download` | operation, after the `head` of its file | bytes of the file (OT-SES-114) |
| `20` | `RESET` | both | WebSocket only (section 11) | one byte, a stream reset code |

- **OT-SES-105.** A reader MUST refuse a frame on a stream or in a direction the table does not give it (`frame-order`):
  `OPEN` that is not the first frame of the client direction of an operation stream, a second `OPEN`, `HELLO` on an
  operation stream, `MESSAGE` on the control stream, `PUSH` on a stream that is not a client channel, `DATA` on a stream
  of another shape than the two file shapes or in the direction that carries no file, `PROBLEM` or `PUSH`
  from the client, `AUTHENTICATE` or `REFRESH` from the server, `AUTHENTICATED` or `REFRESHED` from the client, a
  `REFRESH` before readiness, a `REFRESHED` that answers no `REFRESH`, an `AUTHENTICATED` or a `PROBLEM` that refuses an
  `AUTHENTICATE` when the client reads it before it has started to write its `AUTHENTICATE`, a control `PROBLEM` that
  answers neither a `REFRESH` (OT-SES-262) nor an `AUTHENTICATE` as OT-SES-221 writes it, any frame on the control
  stream after the `PROBLEM` that refuses an `AUTHENTICATE`, any frame other than a `RESET` (OT-SES-920) after the
  terminal frame of its direction, and `RESET` on WebTransport. One frame is judged by OT-SES-325 instead: a `DATA` in the
  client direction of a `file-upload` before any `head`, also before a `request` that the operation needs, is 400
  `invalid-data`, `data-before-head`, never `frame-order`.

### 3.3 Protocol objects

The payloads are objects of fixed types, written as `protocol.md` section 4 writes an object: on MessagePack an array of
the members in position order (OT-WIRE-520), on JSON an object keyed by the member names in position order
(OT-WIRE-525), every member always present (OT-WIRE-551), and read by the same strict readers (OT-WIRE-521, 526). The
positions are the order of D17 (no `Order`, so ascending by name).

| Object | Members (position, name, kind) |
| --- | --- |
| `Hello` | 0 `version` `string` |
| `Authenticate` | 0 `token` `nullable<string>` (null: an anonymous session, OT-SES-226) |
| `Authenticated` | 0 `expiresIn` `duration` |
| `Refresh` | 0 `token` `string` |
| `Refreshed` | 0 `expiresIn` `duration` |
| `Open` | 0 `operation` `string`, 1 `parameters` the parameters object of the operation (a `RecordOpen` for a record hub's `Open`, OT-SES-700) |
| `RecordOpen` | 0 `id` `nullable<uuid>` |
| `Push` | 0 `operation` `string`, 1 `value` the `response` type of the named `push` operation |
| `Problem` | 0 `detail` `nullable<string>`, 1 `errors` `list<ProblemError>`, 2 `status` `int32`, 3 `title` `string`, 4 `type` `string` |
| `ProblemError` | 0 `message` `string`, 1 `path` `string` |

- **OT-SES-110 (the parameters object).** The parameters object of an operation is an object whose members are the
  operation's `parameters`, in the order the catalog lists them (the order of the path, OT-CAT-062): member i is at
  position i and has its parameter's type. An operation without parameters has the object without members (`90`, `{}`).
  A reader MUST read `Open.operation` first, resolve it (section 5.2) and then read `parameters` with that operation's
  types; a fault in them is `invalid-data` (section 6).
- **OT-SES-111.** `Hello.version` MUST match `^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$`; a non-null `Authenticate.token` and
  `Refresh.token` MUST be 1 to 8,192 bytes of UTF-8; `expiresIn` MUST be greater than zero and at most 86,400,000,000 microseconds (24 hours, the ceiling of
  OT-SES-224). A reader MUST refuse another
  value (`protocol-violation` on the control stream). A server never has to send a lifetime of zero or less: it refuses
  such a credential (OT-SES-224).
- **OT-SES-112 (depth).** The protocol object around a value (`Open`, `Push`) adds no level to the depth limit of
  OT-WIRE-600: the 64 levels count from the value (the parameters object, `Push.value`, a `MESSAGE` payload), so every
  value that is legal in a `MESSAGE` is legal in a `PUSH`.
- **OT-SES-113 (`FileHead`).** A file crosses a session as one `MESSAGE` that holds its `FileHead`, the `head`, and then
  its bytes in `DATA` frames (OT-SES-114). `FileHead` is an object of a fixed type like those above. It is a protocol
  type, never a catalog type name.

  | Object | Members (position, name, kind) |
  | --- | --- |
  | `FileHead` | 0 `contentLength` `nullable<int64>`, 1 `contentType` `string`, 2 `fileName` `nullable<string>` |

  `contentLength` is null or at least 0 (a negative value is `negative-length`) and is the number of bytes of the file.
  `contentType` is one of the media types of the operation's `file` (`catalog.md` OT-CAT-067), compared byte for byte.
  `fileName` is null or a valid UTF-8 string (invalid UTF-8 is `invalid-utf8`) that is checked in this order: 1 to 255
  bytes of UTF-8 (`file-name-length`), holding no `/`, no `\`, no character of general category `Cc` and no
  bidirectional control character (the Unicode property `Bidi_Control`: U+061C, U+200E, U+200F, U+202A to U+202E and
  U+2066 to U+2069) (`file-name-character`), and not `.` or `..` (`file-name-reserved`).
- **OT-SES-114 (`DATA`).** The payload of a `DATA` is the next bytes of the file whose `head` came before it, as they are:
  no value of the session codec, no base64 and no header, the same on a MessagePack and on a JSON session. It is never
  empty (`empty-data`). In this text a chunk is the payload of one `DATA`. The frame has the layout, the limits and the judging of a
  `MESSAGE`; only its payload is not decoded.

## 4. The control stream

### 4.1 Opening

- **OT-SES-200.** The first stream a client opens on a session (on WebTransport the one with the lowest stream id, on the
  WebSocket the id 0) MUST be the control stream, and its first frame MUST be `HELLO`. A server MUST close the session
  (`protocol-violation`) when the first frame of the first stream is not `HELLO`, or when `HELLO` is the first frame of any
  other stream. Streams that arrive after the control stream and before readiness are OT-SES-223.
- **OT-SES-201.** The control stream lives as long as the session. A side that receives the end (FIN) or a reset of the
  control stream MUST close the session (`protocol-violation`), unless the session is closing. On WebTransport, a
  `WT_SESSION_GONE` reset of the control stream is not such a reset: a side that reads one while the session is not
  closing MUST wait for the session's end for five seconds on the session clock (the same fixed five seconds as
  OT-SES-266), closing the session (`protocol-violation`) if the session has not ended when those five seconds pass,
  and letting the session close stand if it arrives first (OT-SES-241).
- **OT-SES-202.** A fault on the control stream (any refusal of section 3 or 4) MUST close the session
  (`protocol-violation`); the control stream is never reset alone. A post-authentication control-stream write that the
  transport does not take within 30 s closes the session `overloaded` instead (OT-SES-945). The server's answering
  `HELLO` of OT-SES-211 is the handshake deadline of OT-SES-222. A refusing `PROBLEM` 401 of OT-SES-221 after a taken
  answering `HELLO` is the fixed 5 s of that rule. A client's `HELLO` and `AUTHENTICATE` are the client's
  `handshakeTimeout` of OT-SES-228.

### 4.2 Hello

- **OT-SES-210.** The client's `HELLO` carries the `info.version` of the catalog its code was generated from; the
  server's `HELLO` carries the `info.version` of the catalog it serves. When the majors differ, the server MUST answer its
  `HELLO` and then close the session (`version-mismatch`), and a client that reads a `HELLO` of another major MUST close it
  the same way. Minors may differ in either direction: an operation the server does not have is `unknown-operation`
  (section 5.2), and an operation the client does not know is never sent to it.
- **OT-SES-211.** A server MUST answer `HELLO` before it reads `AUTHENTICATE`. That answering write is bounded by the
  handshake deadline of OT-SES-222, not by OT-SES-945: a peer that withholds control-stream credit MUST NOT hold the
  pre-authentication slot past that deadline. (Point P148.)

### 4.3 Authentication

- **OT-SES-220.** A client MUST send `AUTHENTICATE` right after its `HELLO` (it need not wait for the server's
  `HELLO`), with the bearer token of its principal, or with a null token for an anonymous session (OT-SES-226).
- **OT-SES-221.** A server MUST answer a valid token with `AUTHENTICATED`, whose `expiresIn` is the remaining lifetime of
  the session's credential (OT-SES-224), and a refused token with a `PROBLEM` on the control stream (401
  `unauthenticated`, `detail` null) followed by a session close (`unauthenticated`). After that `PROBLEM` the server
  MUST NOT write another frame on the control stream. A server MUST NOT echo the token, or
  say why it was refused, in any field. When a refused `AUTHENTICATE` has arrived while the answering `HELLO` of
  OT-SES-211 is still not taken, the server keeps waiting on that `HELLO` write under the handshake deadline of
  OT-SES-222 and MUST NOT extend the wait to OT-SES-945 or to the 5 s of this rule: at the deadline it closes
  `handshake-timeout` without sending that `PROBLEM`. After that answering `HELLO` has been taken, a refusing
  `PROBLEM` 401 that the transport has not taken is bounded by 5 s, fixed with no option, counted on the session clock
  from when writing that frame to the transport starts (until the transport has taken the whole frame, as OT-SES-945
  defines taken and send buffering). When the 5 s pass, the server MUST close the session `overloaded` (on WebTransport,
  code 7 with reason `overloaded`, OT-SES-240, and the 2 s bound of that rule for the close capsule; on the WebSocket,
  abort the transport as OT-SES-943 says, with no close frame, whatever pings the peer sends) and report it closed
  `overloaded`, delivering nothing further (OT-SES-266). (Point P148.)
- **OT-SES-222.** A server MUST close a session (`handshake-timeout`) 10 s after the session was established when any of
  these holds: the client's `HELLO` has not arrived; the client's `AUTHENTICATE` has not arrived; or the transport has
  not taken the whole of the server's answering `HELLO` of OT-SES-211 (including when a refused `AUTHENTICATE` waits for
  that write under OT-SES-221). Closing tears down the transport when withheld credit keeps the close from going. A
  second `AUTHENTICATE` is `frame-order` (`protocol-violation`): a session has one subject for its life, and a new token
  of it travels in `REFRESH` (section 4.5). (Point P148.)
- **OT-SES-223.** A client MUST NOT open an operation stream before it has read `AUTHENTICATED`. A server MUST reset with
  `refused`, without reading it, a stream that arrives before the server is ready. A server becomes ready no later than the
  moment it hands `AUTHENTICATED` to the transport for sending: it may become ready earlier, and then serves a stream that
  arrives before that write call, which only a client that broke the first sentence can send; becoming ready after the
  write call returns does not conform. That moment is when the transport has accepted the frame (the write call has been
  made and the frame is queued for the peer, in order), and not when the
  transport reports the write complete or the peer has acknowledged it, which a transport may report long after the
  peer has read the frame. A server MUST NOT reset with `refused`, or otherwise refuse for readiness, a stream that
  arrives after that moment: a client that has read `AUTHENTICATED` cannot open its stream before the server has
  handed that frame over, so a stream it opens is never one that arrived early. A server MAY keep a stream that arrives
  while that write is pending unread until the write has completed; the 10 s of OT-SES-510 run meanwhile, and the stream
  is reset with `timeout` if they end first. (Point P112.)
- **OT-SES-224.** The expiry of a session's credential is the expiry of its token exactly: the expiry the server's
  authentication reports for it, else the token's `exp` claim, else, for an opaque token, the expiry its introspection
  reports; then capped at the server's maximum credential lifetime from the moment the server accepted it (one hour by
  default), so a token without an expiry has one. The maximum credential lifetime is the server option
  `maximumCredentialLifetime`: when it is unset it is one hour, it MUST be at least 30 seconds, the floor of the refresh schedule (the number of the SHOULD below), and at most 24 hours (86,400,000,000 microseconds, the one number of this ceiling and of the
  `expiresIn` bound of OT-SES-111), and a server MUST refuse any other configured value before it serves a
  session, as it refuses an option outside the bounds of
  section 12; a value that no clock arithmetic can add to the moment of acceptance is no lifetime. (Point P113.) A validator's clock tolerance MUST NOT extend it (a tolerance may
  apply to `nbf` and `iat` only). A token whose capped expiry is not later than the moment the server judges it is
  refused (401 `unauthenticated`), so every lifetime a server sends is greater than zero. A lifetime on the wire is
  always relative (`expiresIn`, a `duration` from the moment the server sent the frame), never an instant, so that no
  rule depends on two clocks agreeing. There is no other limit to a session's life: it lasts as long as its credential
  is renewed (section 4.5). A server SHOULD NOT accept credentials whose lifetime is shorter than 30 s: below 20 s the
  floor of OT-SES-265 binds and the refresh goes later than half the lifetime, and below 10 s after its end.
- **OT-SES-225.** A server MUST close the session (`auth-expired`) when its credential's expiry plus the server's grace
  (five seconds by default, at most 30 s) has passed without an accepted `REFRESH`, and MUST close it at once
  (`auth-expired`) when it learns the credential was revoked. A server MUST NOT keep a session open past that point.
  During the grace the session works as before: new calls are served, because every extension still needs a valid token.
- **OT-SES-226 (anonymous session).** A client that has no token sends `AUTHENTICATE` with a null token, and the server
  decides whether to accept it. A client has no token when it has no token provider, and when its provider returns null
  for `AUTHENTICATE`: the two clients behave the same from there on. A server that accepts answers
  `AUTHENTICATED` with the maximum credential lifetime as `expiresIn`, measured from the moment the server sends
  `AUTHENTICATED` and not from the moment it accepted `AUTHENTICATE`, so that `expiresIn` equals that lifetime exactly
  and the session's expiry is that lifetime after the send (OT-SES-224). The session is anonymous: it can call only the
  operations whose effective `security.roles` is `null` (`catalog.md` OT-CAT-120), and every other `OPEN` (including an
  operation whose effective `security.roles` is `[]`) is a `PROBLEM` 401 `unauthenticated` (OT-SES-316). The client
  channel of a hub is no operation of the catalog and is never anonymous: on an anonymous session an `OPEN` of the
  channel of a hub that declares a `push` is the same 401, and a hub that declares none has no channel, so that `OPEN` is
  404 `unknown-operation` as on any session (OT-SES-310). An anonymous session has no principal, so it holds no role; OT-SES-312 does not apply when effective
  `security.roles` is `null`, the operation's own or inherited from its hub or service (`catalog.md` OT-CAT-121), so OT-SES-312
  never refuses an anonymous call. Every limit of
  section 12 applies to an anonymous session and to an anonymous operation exactly as it does to an authenticated one.
  An anonymous session cannot be refreshed (a `REFRESH` on it is `frame-order`, `protocol-violation`), so a client that
  has a token provider sends no `REFRESH` on it either; it ends at its
  expiry, and a client that obtains a token opens a new session. A server that refuses anonymous sessions (for example
  when `allowAnonymous` is disabled, as for a server serving no anonymous operation) MAY refuse an anonymous
  `AUTHENTICATE` as it refuses a bad token (OT-SES-221); `allowAnonymous` gates only `AUTHENTICATE` with a null token
  and does not prevent an authenticated session from calling an operation whose `security.roles` is `null`.
- **OT-SES-227 (a fault in the validation of `AUTHENTICATE`).** A server MUST bound the credential validation of
  `AUTHENTICATE` by the server option `credentialValidationDeadline`. It is the one option for the three moments at
  which a server validates a credential: here, for a `REFRESH` (OT-SES-261) and for a REST request (OT-SES-835). When
  the option is unset it MUST be 10 seconds; a configured value MUST be greater than zero and at most 30 seconds, and a
  server MUST refuse any other value before it serves. The deadline is counted from the moment the server calls the
  validator, as at the other two moments. The 10 s of OT-SES-222 bound the arrival of `HELLO` and `AUTHENTICATE`, and the
  taking of the server's answering `HELLO`, and not the validation. A client's own budget (OT-SES-228) counts from the
  moment the session was established and may pass first. A validator that does not return, or that
  ignores cancellation, MUST NOT hold the handshake past the deadline: a validator that yields (it awaits, it is
  asynchronous, it waits on I/O or on a signal) is stopped waiting for at the deadline. A runtime that cannot preempt
  code running on the session's own thread meets this for every validator that yields; a validator that blocks that
  thread cannot be interrupted there, so it is outside the bound of that runtime, and the runtime MUST say so in its
  documentation, saying that such a validator suspends every session and every deadline the thread serves. A runtime
  that can run code where it can be abandoned (a worker, an isolate) SHOULD offer to run the validator there. When such a
  runtime regains control after the deadline it MUST still discard the result and close the session (`internal-error`) as
  below. (Point P97.) If the validation returns inside the deadline,
  the server judges it as OT-SES-221 requires: a valid token is `AUTHENTICATED`, and a refused token is the `PROBLEM`
  and the close `unauthenticated`. A result that arrives at the instant the deadline passes may be judged either way.
  If the deadline passes first, or the validation ends without a result for any reason other than the session closing
  (it throws, or it is cancelled), the server MUST discard the result, including a result that completes later, MUST NOT
  set the session's principal or its expiry, MUST NOT send `AUTHENTICATED`, and MUST close the session
  (`internal-error`). It MUST NOT write a `PROBLEM` on the control stream for that outcome. The close reason is the
  code's name only (OT-SES-240). A session that is already closing owes neither that close nor a `PROBLEM`
  (OT-SES-241). This close is not `handshake-timeout`: that code is for a `HELLO` or an `AUTHENTICATE` that has not
  arrived, or for the server's answering `HELLO` that the transport has not taken (OT-SES-222), and here the
  `AUTHENTICATE` frame has arrived. A refused token is a judged answer and stays OT-SES-221, so a
  client tells a refusal (a `PROBLEM`, then `unauthenticated`) from a server fault (`internal-error` and nothing before
  it). A validator SHOULD return a refusal, not throw, for a token it cannot read: a throw is an application fault and
  is `internal-error` by this rule.
- **OT-SES-228 (client-side handshake budget).** Starting at session establishment (the connect or upgrade itself is not
  covered by this rule), a client MUST bound the whole handshake by one budget, the client option `handshakeTimeout`,
  counted from the moment the session was established on the session clock, so that a silent server cannot hold the
  client open while keep-alives keep the connection alive. When the
  option is unset it MUST be 10 seconds (the handshake budget of OT-SES-222); a configured value MUST be greater than
  zero and at most 30 seconds, like the other configurable deadlines of section 12, and a client MUST refuse any
  other value before it opens a session. The single budget covers every wait of the handshake:
  1. obtaining the token to send and waiting for the transport to take the client's `HELLO` and `AUTHENTICATE`;
  2. waiting for the server's `HELLO` to arrive whole;
  3. waiting for the server's `AUTHENTICATED` or refusing `PROBLEM` (401 `unauthenticated` with `detail` null,
     OT-SES-221) to arrive whole;
  4. waiting for the server's `unauthenticated` close after reading that refusing `PROBLEM`.

  The budget ends, and the handshake completes, when the client has read whole an `AUTHENTICATED` that answers its
  `AUTHENTICATE` and that no rule of sections 3 and 4 refuses, whether or not the transport has reported the client's
  writes complete. A frame or close that arrives at the instant the budget passes may be judged either way, and a
  session that another rule (such as OT-SES-940 or OT-SES-943) has already ended keeps the code of that rule. If the
  budget passes before the handshake completes, the client MUST close the session (`handshake-timeout`, OT-SES-240). A
  token provider that fails (it throws, its asynchronous answer is an error, or it returns the empty string) fails the
  handshake at that moment with that failure, and the client MUST close the session (`internal-error`), when it has
  opened one: nothing of the failure
  is on the wire (OT-SES-240). A provider that returns null has not failed: the client sends `AUTHENTICATE` with a null
  token (OT-SES-226). After a client has read the refusing `PROBLEM`, the client MAY report the
  failure as soon as it has read the `PROBLEM`, and MUST NOT close the session because of that refusal before the
  server's close has arrived or the budget has passed. A close that another rule requires (such as OT-SES-201,
  OT-SES-202 or OT-SES-940) and a close that the application asks for are not delayed. Any frame before the server's
  `HELLO` (a 401 `unauthenticated` `PROBLEM` included, OT-SES-211), an `AUTHENTICATED` or a refusing `PROBLEM` read
  before the client has started to write its `AUTHENTICATE`, any other `PROBLEM` on the control stream during the
  handshake (any `PROBLEM` other than the refusing `PROBLEM` 401 `unauthenticated` with `detail` null of OT-SES-221) and
  any frame on the control stream after the refusing `PROBLEM` is a protocol violation (`frame-order`, OT-SES-105): the
  client MUST close the session (`protocol-violation`) at once unless the server has already closed it. Whenever the
  session ends before the handshake completes, whichever side or rule ends it, the handshake fails at the moment the
  client decides to close or learns of the end, without waiting for the peer to answer the close or for its own close to
  be taken. It fails with the refusing `PROBLEM` when the client has read one that no rule of sections 3 and 4 refuses,
  with the provider's failure when that is why the client closes, and otherwise with the name with which the session is
  reported closed. The client session ends with that close. (Point P139.)

### 4.4 Readiness

The session is ready on the server when it sends `AUTHENTICATED`, and on the client when it reads it. From then on the
control stream carries only `REFRESH`, `REFRESHED`, the `PROBLEM` that refuses a `REFRESH`, `DRAIN` and the session close.

### 4.5 Refreshing the credential in place

A client renews the credential of an open session with `REFRESH`. The session, every stream of it and all the state the
server keeps for it (hub instances, group membership, client channels, record streams, caches) stay as they are.

- **OT-SES-250.** A client MAY send `REFRESH` with a new bearer token of its principal at any time after readiness, and
  MUST NOT send another before it has read the answer to the previous one. A `REFRESH` before readiness, or on an anonymous
  session, is `frame-order` (`protocol-violation`).
- **OT-SES-251.** A server MUST judge the `REFRESH` frames of a session one at a time, in the order received, and answer
  each with `REFRESHED` (accepted) or a `PROBLEM` on the control stream (refused). On the control stream a `PROBLEM` is an
  answer and ends nothing by itself.
- **OT-SES-252.** A server MUST count each `REFRESH` when it receives it (OT-SES-256) and then accept it only when all of
  these hold, judged in this order, answering the first that fails with the problem named. The cheap check comes first,
  so that a refused frame costs no token validation:
  1. at least five seconds have passed since the last accepted `REFRESH` of the session: 429 `too-many-calls`;
  2. the token passes the server's validation of a session token (signature, issuer, audience), as `AUTHENTICATE` does,
     and its capped expiry (OT-SES-224) is later than now: 401 `unauthenticated`;
  3. its subject is the session's (for a JWT, the `sub` and `iss` claims; otherwise the subject and issuer the
     server's authentication defines): 403 `subject-changed`, then OT-SES-254;
  4. its capped expiry is later than the session's current expiry: 409 `stale-credential`;
  5. the server's refresh policy accepts the previous and the new principal: 403 `forbidden`. The default policy accepts
     only a newer token: one whose `iat` is later than the `iat` of the session's credential when both have one (else
     check 4 decides alone), so that a session renews only through tokens issued anew and one long-lived token cannot
     be replayed every cap period. Audience and issuer are the validation's; scopes and roles are the role gate's
     (OT-SES-253) and the policy's.

  The waits of steps 2 and 5 are bounded (OT-SES-261).
- **OT-SES-253.** An accepted `REFRESH` MUST replace the session's principal and its expiry in one step, and `REFRESHED`
  carries the new `expiresIn`. From then on every new operation stream, and every client message a record hub
  authorizes (OT-SES-702), is authorized with the new principal. A `unary`, `client-stream` or `file-upload` call already
  running keeps the principal it started with and finishes. A stream that lives on (a `server-stream`, `duplex` or
  `file-download` whose server direction has not ended, a client channel, a record hub) is re-judged (a stream whose
  `OPEN` the check of OT-SES-317 still holds is not re-judged here: OT-SES-317 judges it against the new principal when
  the call is let through): the server MUST start this re-judge when the credential is replaced and MUST NOT wait for
  `REFRESHED` to be taken by the transport, running the role gate of OT-SES-312 against the new principal (an open
  anonymous `server-stream`, `duplex` or `file-download`, whose effective `security.roles` is `null`, bypasses OT-SES-312
  and therefore survives refresh re-judge regardless of the new principal's roles; the optional per-call rate limit of
  OT-SES-317 is not re-run on refresh re-judge), and for a record hub also the record read check of OT-SES-700, and end
  each stream that fails as OT-SES-259 requires: a `PROBLEM` 403 `forbidden` after the cancelled handler has returned, or
  a reset `internal-error` and no `PROBLEM` when the deadline passes first. A stream whose server direction has
  ended is not affected. Nothing else about the session changes: no other stream ends, no hub instance, group
  membership or client channel is dropped, and the session's routing identity (its subject) is the same. An
  application callback is not part of this step (OT-SES-260).
- **OT-SES-254.** A `REFRESH` whose token names another subject is a security event, not a renewal: after the `PROBLEM`
  403 `subject-changed` the server MUST close the session (`subject-changed`) (point P69).
- **OT-SES-255.** Any other refused `REFRESH` leaves the session, its principal and its expiry as they were. The server
  does not retry and does not close the session for it; the client MAY send another `REFRESH` with a fresh token while
  the session lasts.
- **OT-SES-256.** A server MUST close a session (`overloaded`) that sends more than ten `REFRESH` frames in sixty seconds,
  counted on receipt; the frame that exceeds the count is not judged.
- **OT-SES-257.** Every server implements `REFRESH`; there is no option that turns it off (point P72). A client that never
  refreshes gets the close of OT-SES-225 at its credential's expiry.
- **OT-SES-258.** A client that refreshes by itself schedules it from the moment it read a lifetime `L` (`expiresIn` of
  `AUTHENTICATED` or `REFRESHED`), at `max(L / 2, min(0.8 L, L - refreshBeforeExpiration))` and not sooner than the floor of OT-SES-265, with
  `refreshBeforeExpiration` five minutes unless the application sets another; it uses a monotonic clock, and after a
  suspend it judges the remaining lifetime first. It asks its token source for a fresh token for every `REFRESH` and
  never sends one token twice; after a 409 `stale-credential` it asks the source to force a new token (not one from its
  cache). After a refusal other than `subject-changed` a client with automatic refresh MUST try again (OT-SES-263), and a client
  without it MAY, backing off: 5 s, 10 s, 20 s, 40 s, then every 60 s, so that a conforming client stays under the ten
  frames a minute of OT-SES-256. A successful refresh resets the
  backoff.
- **OT-SES-259.** The server MUST bound the whole re-judge of one stream (cancelling the call, the handler returning,
  and the terminal `PROBLEM` write) by one deadline, the server option `rejudgeDeadline`; the re-judge starts when the
  credential is replaced and never waits for `REFRESHED` to be taken by the transport (OT-SES-253). When the option is unset the
  deadline MUST be five seconds. An implementation MAY allow the option to be configured. A configured value MUST be
  greater than zero and at most 30 seconds, the ceiling of the grace (section 12), so that one
  demote cannot outlast the other bounded waits of the session and every implementation can arm the deadline. A server
  MUST refuse any other value before it serves a session. A stream is written by one writer at a time, and the handler
  owns it until it returns, so the server MUST NOT interleave the re-judge `PROBLEM` with the handler's writes, and
  it MUST NOT write that `PROBLEM` until the cancelled handler has returned or been abandoned. If the handler returns
  inside the deadline, exactly one `PROBLEM` 403 `forbidden` follows the return. If the deadline passes first, the
  server MUST reset the stream with `internal-error`, abandon the handler, and write no `PROBLEM` (OT-SES-501). A peer
  that never reads the stream MUST NOT stall the control loop or session teardown: the wait to write that `PROBLEM` is
  inside the same deadline, and when it passes before the `PROBLEM` is written the server resets and goes on to the
  next stream and back to the control loop. On the WebSocket a frame whose write has started is on the wire and is
  finished (OT-SES-943). Every frame of the stream that has not started, the `PROBLEM` included, is discarded, and the
  `RESET` is the next frame of that stream: the deadline bounds the wait for the writer, the handler and the start of the
  write (point P108). A session that is already closing abandons the handler by that close
  (OT-SES-241) and owes neither this reset nor the re-judge `PROBLEM`.
- **OT-SES-260.** An application callback is never required for a refresh to succeed: the replacement of the credential
  and the re-judge of OT-SES-253 do not depend on one. The hook after an accepted refresh (`onCredentialRefreshed`, the
  informative surface below) is such a callback: a server MAY offer it, and a server that does not behaves as OT-SES-253
  alone. A callback that throws is an internal failure, not a refusal. When a server has written `REFRESHED` and the callback
  throws, the credential replacement stands, the re-judge of OT-SES-253 still runs, and the server then MUST close the
  session (`internal-error`). If the callback throws while the `REFRESHED` write is still not taken by the transport,
  the server MUST close the session (`internal-error`) at once, without waiting for the re-judge: the close ends every
  stream and cancels every call (OT-SES-241, OT-SES-945). The close reason is the code's name only (OT-SES-240): the exception's text is not on the
  wire, and the server MUST NOT write a `PROBLEM` on the control stream for it (a second answer, OT-SES-251).
- **OT-SES-261.** A server MUST bound the credential validation of OT-SES-252 step 2 and the refresh policy hook of
  step 5 of one `REFRESH` by one deadline, the server option `credentialValidationDeadline`, with the default and the
  bounds that OT-SES-227 gives, because step 2 validates a refresh token as `AUTHENTICATE` does. The deadline starts
  when step 2
  starts and covers both waits of that `REFRESH`. The checks that do not call out (step 1, steps 3 and 4, and the flood
  count of OT-SES-256) are not part of this wait. This rule applies on every session transport.
  If step 2 or step 5 returns inside the deadline, the server judges that result as OT-SES-252 requires. A judged refusal is
  that step's `PROBLEM`, and the session, its principal and its expiry stay as they were (OT-SES-255). An acceptance
  continues with the later steps.
  If the deadline passes first, or the validator or the policy hook ends without a result for any reason other than the
  session closing (it throws, or it is cancelled), the server MUST discard the result,
  including a result that completes later, MUST NOT replace the principal or the expiry, and MUST close the session
  (`internal-error`). It MUST NOT write a `PROBLEM` on the control stream for that outcome. The close reason is the
  code's name only (OT-SES-240): no exception text and no token. A session that is already closing owes neither that
  close nor a `PROBLEM` (OT-SES-241).
  This deadline is not OT-SES-222. That rule closes `handshake-timeout` when `HELLO` or `AUTHENTICATE` has not arrived,
  or when the transport has not taken the server's answering `HELLO`, in 10 seconds. A `REFRESH` frame has arrived, so
  an expiry here is `internal-error`, the same outcome as a validator that throws.
  This deadline is not OT-SES-259. The re-judge deadline bounds work on one live stream after a refresh has been
  accepted. This deadline bounds work on the control loop before acceptance. It uses the same 30 second ceiling so one
  refresh cannot outlast the other bounded waits of the session (the grace and one re-judge). A hook
  that does not return, or a validator that ignores cancellation, MUST NOT hold the control loop past the deadline, with
  the same meaning for a runtime that cannot preempt as in OT-SES-227: it is bound for every validator and hook that
  yields, it documents that one which blocks its thread is outside the bound, and after the deadline it discards the
  result and closes `internal-error`.
- **OT-SES-262.** After a client has read `AUTHENTICATED`, the control stream carries `REFRESHED`, and a `PROBLEM`, only as
  the answer to a `REFRESH` the client has sent and has not yet read the answer to (OT-SES-250, OT-SES-251). A client that
  reads either frame when no `REFRESH` of its own awaits an answer, as on an anonymous session, where no `REFRESH` can
  exist (OT-SES-226), or after the answer to its last `REFRESH`, MUST refuse it (`frame-order`, OT-SES-105) and close the
  session (`protocol-violation`, OT-SES-202). It MUST NOT apply the lifetime, report a refresh or a failed refresh, or
  otherwise act on the frame. A `REFRESH` awaits its answer until the answer is read or the session closes: a cancel or a
  local timeout of the application does not end the wait. The close reason is the code's name only (OT-SES-240). A
  session that is already closing owes no second close (OT-SES-241).
- **OT-SES-263 (a token provider that fails).** A client with automatic refresh (OT-SES-258) that asks its token provider
  for the token of a `REFRESH` and gets an exception or no token is in the state of a client whose `REFRESH` was refused
  with a status other than `subject-changed`: it sends no frame, it reports `authenticationRefreshFailed` once for that
  attempt (the failure of the provider stays in the client: nothing of it is on the wire; the report may carry the local problem
  `token-provider-failed` of OT-SES-412), and it MUST try again. The
  delay before the next attempt is 5 s after the first failed attempt, then 10 s, 20 s and 40 s, and every 60 s from the
  fifth on, whether a failed attempt was a refusal of a `REFRESH` or a failure of the provider, the two counted together;
  a refresh that succeeds resets the schedule, so that the next failure waits 5 s. The session goes on until its
  credential's expiry plus the grace (OT-SES-225), as after any failed refresh. A client without automatic refresh makes no
  attempt of its own and has no schedule. (Point P114.)
- **OT-SES-264 (a client that loses its transport).** A client whose control stream is lost to a failure of its own
  transport (not a reset or a FIN that the server sent, which is OT-SES-201), or whose write of a frame of the control
  stream fails, a `REFRESH` included, ends the session as a lost connection: it closes its side of the transport with no
  session close code (OT-SES-240), it reports
  the session closed as `going-away` (OT-SES-242), it reports every call that had not ended as failed with `going-away`
  (OT-SES-241, after what OT-SES-266 has it deliver), and it opens no further call: a call opened afterwards fails at once with the same report and writes
  nothing. It does not keep the session open for the server to close it at its credential's expiry plus the grace, and it
  does not rethrow the error of the write as the failure of a refresh: a `refreshAuthentication()` that is waiting for its
  answer fails with the report of the closed session (`going-away`), and an automatic refresh reports
  `authenticationRefreshFailed` once (it may carry the local problem `connection-lost` of OT-SES-412) and then the
  closed session. The report of the closed session is the one signal that
  the host of the application has, as a lost connection has no other. A write that does not fail but is not taken by the
  transport is not this rule: it closes `overloaded` at 30 s (OT-SES-945). (Point P115.)
- **OT-SES-265 (a floor for the automatic refresh).** A client that refreshes by itself sends its first automatic
  `REFRESH` no sooner than 10 s after it read `AUTHENTICATED`, and each later one no sooner than 10 s after it sent the
  previous `REFRESH` when that was answered with `REFRESHED`: the moment of OT-SES-258 is the later of its schedule and
  this floor, counted on the monotonic clock. A lifetime that the peer sends does not move the floor. Without it a
  server that answers every `REFRESH` with a lifetime of one microsecond would drive the token source of the client at
  the rate of a round trip, and OT-SES-256 protects the server, not the client. After a refusal or a failure the
  backoff of OT-SES-258 and OT-SES-263 applies and not this floor. The schedule of OT-SES-258 is never earlier than
  half the lifetime, so the floor binds only a lifetime shorter than 20 s, which a server that follows the SHOULD of
  OT-SES-224 (30 s) never issues. A lifetime of 10 s to 20 s is refreshed at 10 s, before it ends (the first one, whose 10 s count from reading
  `AUTHENTICATED`, within the grace if the frame was slow); a shorter one is
  refreshed after it ended, and the session lives on only if the server accepts that `REFRESH` within its grace
  (OT-SES-225), else it closes `auth-expired`. A hostile server can make a client send at most nine `REFRESH` frames in
  any closed 60 s window (it alternates `REFRESHED` and a refusal, 10 s and 5 s apart), under the ten of OT-SES-256; the five seconds
  of the backoff alone would allow thirteen. (Point P131.)

The client surface mirrors the authentication refresh of SignalR, so that a developer who knows one knows the other
(informative): an option `enableAutoRefresh` (default true) and `refreshBeforeExpiration` (default five minutes); a
token provider called for each refresh, with a flag that forces a new token (after a 409); a method `refreshAuthentication()` that answers the new lifetime; events
`authenticationRefreshed` and `authenticationRefreshFailed`. The client also has the option `handshakeTimeout` (default
10 seconds, at most 30 s, OT-SES-228). The server surface: `maximumCredentialLifetime` (default one
hour, at most 24 hours, OT-SES-224), `expiryGrace` (default five seconds, at most 30 s), `heldInputDeadline` (default
five seconds, at most 30 s, OT-SES-266), `rejudgeDeadline` (default five seconds, at most 30 s,
OT-SES-259), `terminalWriteDeadline` (default five seconds, at most 30 s, OT-SES-944, OT-SES-824, OT-SES-825), `requestTimeout` (no default, OT-SES-825, OT-SES-826),
`credentialValidationDeadline` (default 10 seconds, at most 30 s, OT-SES-227, OT-SES-261, OT-SES-835),
`rateLimitTimeout` (default 20 ms, 0 disables the timeout, no ceiling, OT-SES-317), `failureModeDeny` (default `false`,
OT-SES-317), a refresh policy hook given
the previous principal, the new principal, the
new expiry and the session (the equivalent of `OnAuthenticationRefresh`), and a hook after an accepted refresh that hubs
can use to re-check group membership (`OnAuthenticationRefreshed`, `onCredentialRefreshed`, OT-SES-260).

### 4.6 Drain

- **OT-SES-230.** A server that wants a session to end writes `DRAIN` on the control stream. After it, the server MUST
  reset every new operation stream with `refused`, MUST let the open ones run until they end or its drain deadline
  passes, and then MUST close the session (`going-away`). A client that reads `DRAIN` MUST NOT open another operation
  stream on that session and SHOULD open a new session for new calls.
- **OT-SES-231.** A server that stops without draining closes every session with `going-away`.

### 4.7 Closing a session

| Code | Name | WebSocket close code | Meaning |
| --- | --- | --- | --- |
| 0 | `done` | 1000 | the client or the server ends the session normally |
| 1 | `protocol-violation` | 4001 | a fault this specification names as a session fault |
| 2 | `version-mismatch` | 4002 | the catalog majors differ (OT-SES-210) |
| 3 | `unauthenticated` | 4003 | the token was refused (OT-SES-221) |
| 4 | `auth-expired` | 4004 | the credential expired without a refresh, or was revoked (OT-SES-225) |
| 5 | `going-away` | 4005 | the server drains or stops (section 4.6) |
| 6 | `handshake-timeout` | 4006 | `HELLO` or `AUTHENTICATE` did not arrive in time, or the server's answering `HELLO` was not taken in time (OT-SES-222), or the client's handshake budget expired (OT-SES-228) |
| 7 | `overloaded` | 4007 | the session exceeded a resource cap of section 12, sent too many `REFRESH` frames (OT-SES-256), or a frame write was not taken in the time of OT-SES-221, OT-SES-943 or OT-SES-945 |
| 8 | `internal-error` | 4008 | the side that closes cannot go on for a fault of its own: a client whose token provider failed during the handshake (OT-SES-228), or a server, including a throwing application callback after `REFRESHED` (OT-SES-260), a validation of `AUTHENTICATE` that misses its deadline or throws (OT-SES-227) and a refresh validation or policy hook that misses its deadline or throws (OT-SES-261) |
| 9 | `subject-changed` | 4009 | a `REFRESH` named another subject (OT-SES-254) |

- **OT-SES-240.** A side closes a session with one code of the table: on WebTransport as the application error code of the
  session close, on the WebSocket as the close code of the table. The reason MUST be the code's name, in ASCII, and
  nothing else: never peer-supplied text, a token, an exception message or a path. A connection the transport ends with
  no session close code (OT-SES-021, OT-SES-940) is not this close: there is no code and no reason, and OT-SES-242
  reports it; the closes that a transport writes when it is given no code (code 0 or 1000 with an empty reason) are
  not this close either. On WebTransport, sending the close capsule of every session close on the CONNECT stream is
  bounded to 2 s on the session clock (as OT-SES-942 bounds a WebSocket close frame). Within those 2 s the peer MUST have
  acknowledged the capsule and ended its side of the CONNECT stream (FIN or reset), whatever the send-buffering setting
  of OT-SES-945: local acceptance into a send buffer does not satisfy the bound. When the 2 s pass without both, the
  side MUST reset its sending direction of the CONNECT stream if that has not completed, and MUST send `STOP_SENDING`
  with `WT_SESSION_GONE` if the peer's direction is still open (a reset alone is not enough once all data and the FIN
  are acknowledged). At that moment the session's transport has ended for OT-SES-005 and the session slot is free,
  whatever the peer does afterwards (PINGs and ACKs of the server's PINGs do not hold the slot). If the connection then
  holds no other session, the server also closes the connection. A side's report of its own close MUST NOT wait for the
  close capsule, for that reset, for `STOP_SENDING`, or for the peer to finish. When a side learns that the peer closed
  the session (a close capsule, or a FIN or reset of the CONNECT stream), it MUST end its own sending direction of the
  CONNECT stream if that has not completed, and MUST send `STOP_SENDING` with `WT_SESSION_GONE` if the peer's direction
  is still open. The session's transport has ended for OT-SES-005 and the session slot is free at the latest 2 s after
  it learned of that close, on the session clock, whatever the peer does afterwards (PINGs and ACKs of the server's
  PINGs do not hold the slot). If the connection then holds no other session, the server also closes the connection. A
  side's report of the peer's close MUST NOT wait for that reset, for `STOP_SENDING`, or for the peer to finish.
- **OT-SES-241.** The close of a session ends every stream of it at once; no terminal frame is owed. A client reports
  each call that had not ended as failed with the close's name, after what OT-SES-266 has it deliver first, and a call
  opened afterwards fails at once with the same report and writes nothing.
- **OT-SES-266 (what had arrived is delivered before a call reports the end of its session).** This rule applies when a
  side learns that the peer closed the session with a session close code (OT-SES-240) other than `protocol-violation`, or
  that the connection was lost: an end with no session close code (OT-SES-021, OT-SES-242, OT-SES-264, OT-SES-940). The
  side MUST then deliver to the application what it had
  already received for each call that had not ended, and only then report the end to that call. This holds on both
  sides:
  - a client delivers every result and every item of an operation stream: the response of a `unary`, a `client-stream`
    or a `file-upload` that is complete, the `MESSAGE` frames of a `server-stream`, a `duplex` or a record hub, the
    `PUSH` frames of a client channel, and the `head` and the `DATA` frames of a `file-download`;
  - a server gives the handler of a `client-stream`, a `duplex`, a record hub or a `file-upload` the client's `MESSAGE`
    and `DATA` frames that had arrived.

  What "had arrived" and "deliver" mean:

  - A frame had arrived when the side had read all of its bytes from the transport, on the WebSocket the whole message
    that holds it, when it learned of the end. A side does not read the transport further for this rule, and what the
    transport still holds is not delivered: on WebTransport an endpoint aborts reading every stream of a session once it
    learns that the session ended (draft-ietf-webtrans-http3-17 section 6, from-IETF-text). Whether the application had
    asked for a frame does not matter. On the WebSocket that is every whole message before the close frame, which no data
    frame follows (RFC 6455 section 5.5.1).
  - A side takes the received frames of a stream in their order and judges them as on an open session. A frame or a value
    that it refuses is not delivered, nor is anything after it, and the call fails with that reason (OT-SES-341,
    OT-SES-342).
  - A received `END` completes what it ends: the call on a client, the request stream of the handler on a server (unless
    anything of that stream is withheld or dropped, below). A
    received `PROBLEM` fails the call with that problem. A `unary`, `client-stream` or `file-upload` call returns its
    response only when the `END` after it was received too; without it the call fails with the close's name and the
    response is not delivered. Every other call without a received terminal frame fails with the close's name, and every
    request stream without a received `END` fails, after the last received item, so that a cut stream or file never looks
    complete.
  - A frame of which only a part had arrived is discarded. It is not delivered and it is not a fault of its own.
  - A side writes nothing for these calls: no terminal frame and no reset of this protocol (OT-SES-241). The reset of every stream of the session that WebTransport requires
    (draft-ietf-webtrans-http3-17 section 6) is the transport's.
  - What had arrived stays available to the handler after the cancellation below is signalled, until it takes it, it returns or the
    time of the next bullet has passed.
  - A server holds the input of a session that ended, and the calls of it that it has not started, for a limited time
    from the moment it learned of the end: the server option `heldInputDeadline`. When the option is unset it MUST be
    five seconds. A configured value MUST be greater than zero and at most 30 seconds, and a server MUST refuse any
    other value before it serves a session (the name of the option is a maintainer decision). When the time has passed, the server drops the input that no handler has
    taken and starts none of those calls, and the request stream of a handler whose input was dropped fails. The
    session's slot is not held for this: it is free when the transport has ended (OT-SES-005). (A maintainer decision.)
  - A server still runs the handler of a call that it had not yet started, with that cancellation already signalled, when
    it had read the call's `OPEN`, and for a `unary`, a `server-stream` or a `file-download` its request to the `END`
    (OT-SES-321), an open session would not have refused it (section 5.2, OT-SES-223, OT-SES-230, OT-SES-951), and the time of
    `heldInputDeadline` has not passed.
  - A credential still binds a server after the session ended. Once the expiry of the session's credential plus the grace
    has passed, or the server has learned that the credential was revoked (OT-SES-225), it starts no handler of that
    session, gives no handler anything more and drops what it holds for them. A call whose handler a re-judge has
    cancelled (OT-SES-253) is given nothing more either: the close abandons that handler (OT-SES-259).
  - What a side holds for delivery stays under the limits and the charges it had before the end (OT-SES-353, OT-SES-930)
    until it is handed to the application or dropped. The end raises no limit. When the application cancels or gives up
    a call, what is held for it is dropped.
  - A call that had already ended is not changed. In particular a call whose stream was reset, by either side, before the
    end stays ended by that reset (OT-SES-501, OT-SES-920), and nothing of it is delivered on account of this rule. A
    reset that the end of the session itself brings is not such a reset: a `WT_SESSION_GONE` reset, which may arrive
    before the session close does (draft-ietf-webtrans-http3-17 section 6), and the implicit reset of a closed connection
    (RFC 9000 section 10.2). When the session has not ended five seconds after a side read a `WT_SESSION_GONE` reset, on
    the session clock, the side MUST treat it as a reset of the call with no application error code
    (draft-ietf-webtrans-http3-17 section 4.4), read as `internal-error` (OT-SES-500). The five seconds are fixed (a
    maintainer decision).
  - The report that the session closed MUST NOT wait for the application to take what is delivered. Each call still gives
    its items before it reports its own end.

  A side that ends the session itself does not deliver (a maintainer decision): a drain deadline or a stop (OT-SES-230,
  OT-SES-231), `overloaded`, an expired or revoked credential (OT-SES-225), a frame that the peer does not take
  (OT-SES-943, OT-SES-945), or any other close that the side makes, an application's normal
  close (`done`) included (a maintainer decision). It MUST NOT give its calls or its handlers what they had not
  taken, and it starts no handler: each call that had not ended fails with the name the side reports, and every request
  stream of a handler fails. The other side is not bound by this: it learns of a close, or of a lost connection, and
  delivers as above. The silence of OT-SES-940, the idle timeout of OT-SES-021 and the failure of OT-SES-264 are lost
  connections and not ends of this kind.

  However a session ended, a server signals cancellation to every running handler of it as soon as it learns of the
  end, without waiting for the handler to take anything, and a write of a handler to a call of it MUST fail from that
  moment (a maintainer decision). Nothing of that write is sent.

  Wherever this rule withholds or drops anything of a request stream, an item or its `END`, whatever the reason (the
  end by the server itself, a protocol violation, the credential, a re-judge or `heldInputDeadline`), that request stream
  MUST fail and MUST NOT complete, whether or not its `END` had arrived: a handler never reads a cut stream as whole.

  When a session ends on a protocol violation, that is, with the close code `protocol-violation`, sent or received, or
  with a close that OT-SES-242 reports as `protocol-violation` (a code that the table does not hold, or a reason that is
  not the name of the code), a side MUST NOT deliver what the application had not taken and starts no handler: each call
  that had not ended fails with `protocol-violation`. A side that fails a WebSocket connection likewise processes no more
  of the peer's data (RFC 6455 section 7.1.7). (Point P138.)
- **OT-SES-242.** A side that receives a code the table does not hold reports the session closed as `protocol-violation`,
  and so does a side that receives a code of the table with a reason that is not exactly the name of that code
  (OT-SES-240), except the two closes below. A session that ends with no code at all is reported as `going-away`: a QUIC
  close without a session close (which a browser may send, OT-SES-021), a WebSocket close frame that carries no status
  code (OT-SES-940), and the two closes with an empty reason that are no `done` close (whose reason is `done`,
  OT-SES-240): on WebTransport the application error code 0 (a clean end of the CONNECT stream without a close capsule
  is the close with code 0 and an empty message, draft-ietf-webtrans-http3-17 section 6, from-IETF-text; the default of
  `WebTransportCloseInfo` in the W3C WebTransport API is code 0 and an empty reason, from-third-party-text; neither is
  captured) and on the WebSocket the close code 1000 (RFC 6455 section 5.5.1 allows a close frame with a code and no
  reason, from-IETF-text; what a given stack writes when it is given no code is unknown). The client may reconnect, with
  the backoff of OT-SES-960 (points P74 and P132).

## 5. Operation streams

### 5.1 Opening a call

- **OT-SES-300.** A client opens a stream per call and writes `OPEN` with the operation key and the parameters object.
  For a client channel the key is `<hub path>/client`, with no parameters (section 8.2).
- **OT-SES-301.** The operation key is compared byte for byte with the composed paths of the service: no case folding, no
  leading or trailing `/`, no percent-decoding and no matching of values against the placeholders.

### 5.2 How a server resolves a call

A server MUST judge an `OPEN` in this order and answer the first refusal with a `PROBLEM` (section 6):

1. **OT-SES-310.** The key names an operation of this session's service that lists the session transports, or the client
   channel of one of its hubs that declares a `push` operation; otherwise 404 `unknown-operation`. A key that names a `push` operation is 405 `not-allowed`.
2. **OT-SES-311.** The parameters object reads (OT-SES-110); otherwise 400 `invalid-data`.
3. **OT-SES-316.** The session is authenticated, or the operation is anonymous (its effective `security.roles` is `null`,
   OT-SES-226, `catalog.md` OT-CAT-120); otherwise 401 `unauthenticated`. An operation whose effective `security.roles`
   is `[]` is not anonymous and fails here with 401 `unauthenticated` on an anonymous session before OT-SES-312 runs. An
   authenticated session (even one holding no roles) may call an operation whose `security.roles` is `null` like any
   other, even when the server refuses anonymous sessions (`allowAnonymous` disabled). The client channel of a hub is
   never anonymous.
4. **OT-SES-312.** Skipped when the operation's effective `security.roles` is `null` (`catalog.md` OT-CAT-121).
   Otherwise the principal holds at least one role of the effective `security.roles` (nearest-wins: the operation's,
   else the hub's, else the service's, else `[]`, matched ordinally by exact UTF-8 bytes; an empty `[]` matches nobody
   and is always 403 `forbidden`, `catalog.md` 8.2); otherwise 403 `forbidden`.
5. **OT-SES-313.** For a client channel: no client channel of this hub is open on this session; otherwise 409
   `client-already-open` (section 8.2). Passing this check claims the hub's client channel on this session in the same
   step, and a claimed channel counts as open for the next `OPEN`. The claim is released whenever the channel does not
   open, whatever the reason: a denial, a timeout or fault with `failureModeDeny` on, a 403 of the second OT-SES-312, a
   reset, or the end of the session. On a reset the claim is released when the server reads the reset, before it signals
   cancellation to the check, and without waiting for the check to return.
6. **OT-SES-317 (optional per-call rate limit).** A stream arriving after `DRAIN` is reset `refused` (OT-SES-230) and
   never reaches this step. A stream over the operation cap is reset `refused` (OT-SES-951) and never reaches this step.
   A stream that has reached this step counts toward that cap and no longer toward the accepted streams of OT-SES-930.
   When a server configures a per-call rate-limit check, it runs here (after authentication
   OT-SES-316, authorization OT-SES-312 and OT-SES-313, and before request messages are read in OT-SES-314 and before
   handler, hub or client-channel invocation). A check that is waiting holds only its own call: the server goes on
   judging the other `OPEN`s and the control stream of the session while it waits. A denial is a `PROBLEM` 429
   `too-many-calls` with `detail` null (section 6.2). The check's time limit and failure mode are governed by two server
   options (point P140):
   - **`rateLimitTimeout` (server option).** A configurable duration, counted on the session clock (on REST, the server
     clock) from the moment the server invokes the check. When unset, the timeout MUST be 20 ms. A value of 0 disables
     the timeout (the server waits for the check until it returns or the call ends). There is no upper bound. A
     configured value below 0 MUST be refused before serving: option validation fails at construction with an error, and
     the server does not serve (not a session close code). A check that yields (it awaits, it is asynchronous, it waits
     on I/O or on a signal) is stopped waiting for at the timeout, with the same meaning for a runtime that cannot
     preempt as in OT-SES-227: a runtime that cannot preempt documents that a check which blocks its thread is outside
     the bound.
   - **`failureModeDeny` (server option).** A configurable boolean, default `false` (off). When the check times out
     (does not return within `rateLimitTimeout` when greater than 0), the server signals cancellation to the check (if
     cancellable), discards any later result from it and treats the check as failed. On a timeout or any failure of the
     check (an exception or unexpected failure): when `failureModeDeny` is `false`, the server lets the call through to
     the next step of judging; when `failureModeDeny` is `true`, the server refuses the call with `PROBLEM` 500
     `internal-error` with `detail` null and no exception text on the wire (OT-SES-402), and MUST NOT start the
     handler, hub or client channel.
   - If the client reset the stream while the check ran, the server signals cancellation to the check (if cancellable),
     writes no `PROBLEM` and no other frame of the call (on the WebSocket it still answers the `RESET`, OT-SES-920), and
     MUST NOT start the handler, hub or client channel. When the session ends, the server writes no frame (OT-SES-241),
     and does not cancel a check whose call OT-SES-266 may still start; it waits for the check within `rateLimitTimeout`
     and `heldInputDeadline`, and when `heldInputDeadline` passes it cancels the check and drops the call. When
     OT-SES-266 does not start the call (the server ended the session itself, the session ended with the close code
     `protocol-violation` or with a close that OT-SES-242 reports as `protocol-violation`, the request had not arrived
     to its `END` where OT-SES-321 needs it, the credential expired or was revoked, or the stream is a client channel),
     the server signals cancellation to the check (if cancellable) as soon as it learns of that, and drops the call. A check that
     ends because the server cancelled it for a reset, a client abort, the end of the session, OT-SES-824 or OT-SES-825 is not a
     failure of the check, and never lets the call through. When the session ended while the check ran, the server
     starts the handler only when OT-SES-266 has it do so and the check lets the call through (allowed, or timed out /
     failed with `failureModeDeny` `false`); a call the check denied, or whose check timed out or failed with
     `failureModeDeny` `true`, is dropped. When the principal was replaced by a `REFRESH` while the check ran and the
     call is let through, the server runs OT-SES-312 again with the new principal at once when the call is let through
     (the check allowed it, failed or timed out), before OT-SES-314; the check itself is not repeated. On REST, a call that OT-SES-824 ends during the check is answered 401
     at once, without waiting for the check (cancellation signalled if cancellable, later result discarded); a call that
     OT-SES-825 ends during the check is answered 503 `unavailable` at once the same way; and a
     client abort during the check signals cancellation and does not start the handler. This check is not re-run when an
     open stream is re-judged after a `REFRESH` (OT-SES-253). When no per-call rate-limit check is configured, this step
     does nothing. (Point P140.)
7. **OT-SES-314.** The request messages read, within the operation's message limit and, for a `client-stream`, its
   `clientStreamLimit` (OT-SES-355); otherwise 400 `invalid-data` or 413 `payload-too-large`.
8. **OT-SES-315.** The request passes validation; otherwise 422 `validation` with at least one entry in `errors`.
9. The handler runs; its own refusals are section 6.2.

### 5.3 Shapes

| Shape | Client direction | Server direction |
| --- | --- | --- |
| `unary` with `request` (`POST`, `PATCH`) | `OPEN`, one `MESSAGE`, `END` | one `MESSAGE`, `END`; or `PROBLEM` |
| `unary` without `request` (`GET`, `DELETE`) | `OPEN`, `END` | one `MESSAGE`, `END`; or `PROBLEM` |
| `server-stream` | `OPEN`, one `MESSAGE`, `END` | any number of `MESSAGE`, then `END` or `PROBLEM` |
| `client-stream` | `OPEN`, any number of `MESSAGE`, `END` | one `MESSAGE`, `END`; or `PROBLEM` |
| `duplex` | `OPEN`, any number of `MESSAGE`, `END` | any number of `MESSAGE`, then `END` or `PROBLEM` |
| client channel | `OPEN`, `END` | any number of `PUSH`, then `END` or `PROBLEM` |
| `file-download` | `OPEN`, one `request` `MESSAGE` when the operation has a `request`, `END` | `PROBLEM`; or one `head` `MESSAGE`, any number of `DATA`, then `END` or `PROBLEM` |
| `file-upload` | `OPEN`, one `request` `MESSAGE` when the operation has a `request`, then for each file one `head` `MESSAGE` and any number of `DATA`, `END` | one `response` `MESSAGE`, `END`; or `PROBLEM` |

- **OT-SES-320.** Each side MUST send exactly the frames of its row, in that order. A reader MUST refuse another count or
  order (`frame-order`): a second `MESSAGE` of a unary request, a `MESSAGE` before `OPEN` or in a request without
  `request`, a unary response `END` without a `MESSAGE`, a second response `MESSAGE` of a unary or client-stream call.
- **OT-SES-321.** For `unary`, `server-stream` and `file-download` a server MUST read the client direction to its `END` before the handler
  runs, so that a refused request has no effect. For `client-stream` and `file-upload` it MUST NOT send the response
  `MESSAGE` before the client's `END`; it MAY send a `PROBLEM` at any time, so a `file-upload` server may send one
  before the client's `END` (OT-SES-325). For `duplex` the two directions are independent.
- **OT-SES-322.** A `MESSAGE` holds one value of the operation's `request` (from the client) or `response` (from the
  server), as the catalog's type expression names it. A response is never null: an operation that returns nothing
  answers an object without members (`catalog.md` 7).
- **OT-SES-323 (upload order).** The client of a `file-upload` sends `OPEN`, then the `request` `MESSAGE` when the
  operation has a `request`, then the files one after another, each a `head` and zero or more `DATA`, then `END`. A
  `head` with no `DATA` after it is an empty file. The server answers one `response` `MESSAGE` and `END`, or a
  `PROBLEM`. When the operation has a `request`, an `END` before the `request` `MESSAGE` is `frame-order` (OT-SES-320);
  the first `MESSAGE` is always read as the `request`, so a `head` sent first is decoded as the `request` and refused
  400 `invalid-data` (OT-SES-341).
- **OT-SES-324 (download order).** The client of a `file-download` sends `OPEN`, then the `request` `MESSAGE` when the
  operation has a `request`, then `END`. The server answers a `PROBLEM`, or one `head` and zero or more `DATA` and then
  `END` or a `PROBLEM`. A server never writes a file that breaks its descriptor (a media type that is not declared, a
  `fileName` that OT-SES-113 refuses, an empty `DATA`, more bytes than `maxBytes`, or other bytes than
  `contentLength` states). A fault that is known before the `head` (a media type that is not declared, a refused
  `fileName`, or a declared `contentLength` that is negative or over `maxBytes`) is answered 500 `internal-error` there:
  the server sends no `head`, and on REST no status 200. A fault that is found after the `head` is answered with a
  `PROBLEM` 500 `internal-error` in place of the frame that would break the file (on REST the response is aborted,
  OT-SES-822).
- **OT-SES-325 (judging an upload).** A server judges the frames of a `file-upload` as it reads them and answers the
  first fault; the `status` is that of the `PROBLEM`, the `detail` the one below, and the problem code is the one of
  section 6.2. The limits are those of the operation's `file`; a server may lower `maxBytes`, `maxFileBytes`,
  `maxTotalBytes` and `maxFiles` with the option `fileLimits` of the operation, whose members have these names, and never
  raises one: a value above the catalog's MUST be refused before serving. `minFiles` is fixed by the catalog. On REST the same rows
  judge what OT-SES-815 and OT-SES-816 say stands for each frame.

  | Frame | Fault | Answer |
  | --- | --- | --- |
  | `request` `MESSAGE` | does not decode or validate | the 400 of OT-SES-341 or the 422 of OT-SES-315, before any file byte is handed to the handler |
  | `DATA` | before any `head`, also before the `request` `MESSAGE` that the operation needs (it wins over `frame-order`, OT-SES-105) | 400 `invalid-data`, `data-before-head` |
  | `head` | the previous file has fewer bytes than its `contentLength` | 400 `invalid-data`, `file-too-short` |
  | `head` | more than `maxFiles` | 400 `invalid-data`, `too-many-files` |
  | `head` | `contentType` not one of `mediaTypes` | 400 `unsupported-media-type` |
  | `head` | `fileName` refused by OT-SES-113 | 400 `invalid-data`, the code of OT-SES-113 (`invalid-utf8`, `file-name-length`, `file-name-character` or `file-name-reserved`) |
  | `head` | negative `contentLength` | 400 `invalid-data`, `negative-length` |
  | `head` | `contentLength` over `maxFileBytes` | 413 `payload-too-large`, `file-too-large` |
  | `head` | the bytes read of the files before it plus its `contentLength` is over `maxTotalBytes` (computed without overflow, as `contentLength > maxTotalBytes - bytesRead`) | 413 `payload-too-large`, `files-too-large` |
  | `DATA` | empty | 400 `invalid-data`, `empty-data` |
  | `DATA` | past the declared `contentLength` | 400 `invalid-data`, `file-too-long` |
  | `DATA` | the file over `maxFileBytes` | 413 `payload-too-large`, `file-too-large` |
  | `DATA` | all files over `maxTotalBytes` | 413 `payload-too-large`, `files-too-large` |
  | `END` | the last file has fewer bytes than its `contentLength` | 400 `invalid-data`, `file-too-short` |
  | `END` | fewer files than `minFiles` | 400 `invalid-data`, `too-few-files` |

  Within one frame the checks are made in the order of the rows.
- **OT-SES-326 (atomic upload).** A server sends no `response` `MESSAGE` before it has read the client's `END` and every
  check of OT-SES-325 has passed. When the handler returns a `response` before it has read every file, the server reads
  and judges the remaining frames, and a refusal wins over that answer. When the handler raises a problem, or fails
  (OT-SES-410), before it has read every file, the server sends that `PROBLEM` at once, reads no further frame and stops
  the client's sending with `cancel` (OT-SES-332).
- **OT-SES-327 (a client judges a download).** A client applies OT-SES-113, the operation's `mediaTypes` and `maxBytes`
  and the declared `contentLength` to a download it reads; a `DATA` before the `head`, a second `head`, an empty
  `DATA`, a length that does not match at `END` and each other breach is a fault of the frame that OT-SES-342 names. On
  REST, when the response has a `Content-Type` that the operation does not list, a body over `maxBytes` or one that does
  not match its `Content-Length`, or a file name that OT-SES-821 or OT-SES-113 refuses, the client aborts the response and
  reports the call failed.
- **OT-SES-328 (chunk size).** Whoever splits a file into chunks SHOULD write 65,536 bytes in every `DATA` but the
  last. A runtime forwards the chunks that a handler writes as they are written, without coalescing them, and splits one only
  where it would not fit the budget (OT-SES-335). The
  operation's message limit is the only hard limit of a `DATA`, and a server MUST NOT set it below 98,304 bytes for a
  `file-download` or a `file-upload`; a lower configured value is
  refused before serving.
- **OT-SES-329 (a file transfer that makes no progress).** A server MUST end a `file-upload` or a `file-download`, on a
  session and on REST, when it has made no progress for the no-progress timeout. The timeout is 60 s by default, and a
  server may be built with another value for an operation, the option `fileNoProgressTimeout`, which replaces the default
  for that operation alone. The value MUST be greater than zero, and a server MUST refuse any other before it serves:
  there is no ceiling, and no value turns the timeout off. The time is counted on the session
  clock (on REST, the same monotonic clock) and starts again at each progress.
  - **Upload.** Progress is a whole `MESSAGE` or `DATA` of the client direction that the server has read; on REST it is
    bytes of a file, or the whole `request` part, that the server has read from the body. The time is counted from
    the moment the server has read the `OPEN` (on REST, has accepted the request) until it has read the client's `END` (on REST, the end of the body) or
    has decided to answer, whichever comes first.
  - **Download.** Progress is any part of a frame, the `head` or a `DATA`, that the transport has taken, a whole one
    not being needed; on REST it is any bytes of the body. A server MUST write in the parts of OT-SES-947, on REST too,
    so that it learns of a part taken before the whole is. A part that is taken below the minimum rate of that rule is
    no protection: the transfer ends by it, although this timeout starts again. The time is counted from the moment the
    handler gives the descriptor of the file
    until the server has decided to write the terminal frame and the transport has taken the last `MESSAGE` or `DATA` before it, from
    when OT-SES-944 bounds the end; on REST, until the transport has taken
    the whole body. The transport has taken a write when the write to it has completed, on HTTP/3 and WebTransport as
    OT-SES-945 defines it; the narrower meaning of OT-SES-824 stays with the rules that name it.
  - **What is not progress.** A frame of an upload partly read, a frame of another stream, a `REFRESH`, a QUIC PING, a
    WebSocket ping and a pong are none. The timeout does not ask which side is the cause: a client that sends or reads
    nothing and a handler that takes or writes nothing are ended alike. The one time that is not counted is, for
    an upload, the time in which the server has paused the connection for another stream (OT-SES-931). A download is not
    excepted: a server that has paused reading still writes.
  - **The end on a session.** The server cancels the handler and resets the stream with `timeout` (OT-SES-500), sends no
    `PROBLEM`, writes no further frame on the stream (OT-SES-501) and releases its operation slot (OT-SES-951) at the
    reset, whether or not the handler has returned. The session goes on. On the WebSocket a frame whose write has started
    is finished first, and OT-SES-943 ends the connection when that frame is not taken. When nothing of the frame on the
    wire was taken for the whole of the timeout, that is at the same moment, and the connection ends with no `RESET`.
  - **The end on REST.** Before the status the answer is 503 `unavailable` with `Cache-Control: no-store`; it waits for
    the cancelled handler, and is written and aborted, as OT-SES-824 says of its 401. After the status the server aborts
    the response (OT-SES-822).
  - **A paused client.** A client that has paused the connection for a `file-download` (OT-SES-931) applies the timeout
    too, because the server may have written the whole file and then waits for nothing. The timeout is 60 s by default,
    with another value for an operation, greater than zero; a client MUST refuse any other before it opens a session.
    Progress is here that the application takes bytes of that file: the time is counted from the start of the pause and
    starts again whenever it does, so its own timeout does not cut off an application that reads slowly but steadily. The client
    reads on into the room that this makes (OT-SES-931), which is what the server sees. When the client's time passes,
    the client gives up the call: it resets the stream with `cancel`, drops what it holds of it, which ends the pause,
    and reports a timeout itself (OT-SES-510).

  Progress moves no other deadline: a transfer that progresses still ends at its token's expiry, or at that of an anonymous session or call (OT-SES-225, OT-SES-823,
  OT-SES-824), OT-SES-336 and OT-SES-947 set the least rate, and OT-SES-943 bounds a frame of which nothing is taken.
  (Points P143 and P146.)
- **OT-SES-335 (the source of an uploaded file).** A client reads each file of a `file-upload` from a byte stream that its
  application gives it. The client MUST NOT close that stream, however the call ends: it stays the application's. The
  application states no length: `contentLength` is the number of bytes the stream has left when the stream knows it, and
  null when it does not. A side that writes a file on WebTransport with send buffering off (OT-SES-945) MAY write further
  `DATA` frames, and further parts of one (OT-SES-947), before the transport has taken the earlier ones. The window
  starts at 131,072 bytes, two `DATA`
  of the size of OT-SES-328, and a side MAY let it grow as the connection allows, for example to the amount that its QUIC
  stack reports as enough to keep the connection busy. A `DATA` waits while its payload and the payloads written on that
  stream and not yet taken are together more than the window, except that one larger `DATA` is written when none is in
  flight. Within the window the parts of several `DATA` MAY be outstanding at the same time: a side need not wait
  for one part before it writes the next (on the WebSocket it does, OT-SES-943). What is in flight counts toward the bytes buffered per session (section 12), at the charge of OT-SES-930. So that
  an ordinary frame still finds room, the `DATA` in flight on all streams of the session together MUST NOT be charged more
  than half of that budget, the lower mark of OT-SES-932 (8 MiB at the default): a `DATA` that would pass the half waits,
  on whichever stream. A chunk whose `DATA` alone would be charged more than the half could never be written, so on every
  transport the side splits it into several `DATA`, in order and none of them empty, that are each charged no more than the
  half. That happens only with a lowered budget, because the half is 8 MiB at the default and a `DATA` at most 4 MiB. Every `DATA`
  also waits while writing it would take the total of the session past the budget. A side MUST NOT close a session because
  its own window has grown. (Point P144.)
- **OT-SES-336 (the minimum rate of what a client sends).** A server MUST end a `file-upload` whose bytes come in slower
  than a minimum rate, measured over the most recent 20 s of the time counted. The rate is the option
  `minimumUploadRate`, 240 bytes in a second by default, and it is judged once more than `minimumUploadRateAfter` has been
  counted, 5 s by default (point P144 names the source of the numbers). A server may be built with another value of each
  for an operation, which replaces the default for that operation alone. Both MUST be greater than zero, and a server MUST
  refuse any other value before it serves. `minimumUploadRateAfter` MUST also be at most 60 s,
  because a longer time would in effect turn the rule off. The 20 s are fixed, and no value turns the rule off.
  - **Which calls.** Every `file-upload`, called with a token or without one, on a session and on REST. What a client
    sends for any other call is held to the same rate, with the same two options, as OT-SES-510 says.
  - **What is judged.** The bytes the server has read of the upload within the window, divided by the length of the window.
    The window is the last 20 s of the time counted, or all of it while less than 20 s have been counted. Bytes that came
    before the window are no credit: an upload that starts fast and then almost stops ends when its fast bytes have left
    the window. A server MAY keep the window in steps of at most 1 s, so that bytes leave it up to 1 s late.
  - **The bytes.** On REST they are those of the content, without the transfer coding; on a session, those of the client
    direction after the `OPEN`, frame headers included and the stream id of the WebSocket not. They count as they arrive,
    also those of a frame or a part that is not whole yet.
  - **The time.** It is counted on the clock of OT-SES-329, between the same start and end, and only while the server
    waits for the client. The time in which the handler has not taken what it could take is not counted, and neither is the
    time in which the server has paused the connection (OT-SES-931). On the WebSocket, time in which a message of
    another open stream is arriving on the connection (never a stream that has been reset or is over) is tentatively
    not counted while that message is in flight, because it holds the wire and is judged by its own rate (OT-SES-510);
    that exclusion is capped at `n / minimumUploadRate` for each such message (where `n` is the bytes of that message
    and `minimumUploadRate` is the rate in force for it). The tentative exclusion ends and settles when the message
    finishes or when its stream is reset before the message finishes, whichever comes first, charging
    `max(0, elapsed - n / minimumUploadRate)` (computed from the `elapsed` time and `n` bytes accumulated while the
    stream was open) against every waiting upload and single request. Once the handler
    has returned, the server takes the
    bytes itself (OT-SES-326), and all time in which it waits for the client counts. Time that is not counted is no part
    of the window: the window stands still in it, and bytes read in it belong to the moment at which the count stopped.
  - **The end.** A server judges at least once in every second, and ends an upload that is below the rate as OT-SES-329
    ends one without progress: on a session, the reset `timeout`; on REST, 503 `unavailable`.

  Each upload is judged by itself, also when several share a connection. The no-progress timeout of OT-SES-329 applies
  beside this rule. A minimum rate that the HTTP stack of a host enforces by itself on a request body MUST be off for
  every request that this specification serves: such a rate would cut off a pausing `client-stream` after 5 s instead of
  the 60 s of OT-SES-510. (Points P144 and P146.)

### 5.4 Ending a direction

- **OT-SES-330.** A side MUST end each direction it sends with exactly one terminal frame, `END` (either side) or
  `PROBLEM` (the server), and on WebTransport MUST finish that direction (FIN) right after it. Nothing follows a terminal
  frame (OT-SES-105).
- **OT-SES-331.** A direction that finishes (FIN) without a terminal frame MUST be refused (`missing-end`): it is a
  truncated stream, never a complete one.
- **OT-SES-332.** A side that has ended its own direction and will not read the other one any more sends `STOP_SENDING`
  with `cancel` on WebTransport per OT-SES-500 (a `RESET` with `cancel` on the WebSocket); the other side then stops
  sending without a terminal frame. A server MUST do so after a `PROBLEM` sent before the client's `END` (per
  OT-SES-500 on WebTransport), and a server that answers the `OPEN` of a stream as soon as it reads it (a refused client channel, OT-SES-312 and OT-SES-612) is in that case, whatever the client sends next; a server that read the client's `END` before it sent the `PROBLEM` has nothing left to stop.
- **OT-SES-333.** A stream is over when both directions have ended (terminal frame and FIN) or when it was reset.
- **OT-SES-334 (a handler that returns).** A handler of an operation never has to end its call. When it returns normally
  and the server direction of its call has no terminal frame and was not reset, the server ends that direction itself:
  with `END` when the row of its shape in section 5.3 is complete (a `server-stream` or a `duplex`, whatever number of
  `MESSAGE` frames it wrote, none included; a `unary`, a `client-stream` or a `file-upload` that wrote its one
  `MESSAGE`, which OT-SES-326 holds back until the upload was judged; a `file-download` that wrote its `head` and the
  bytes its `contentLength` states, or any number of bytes when it is null), and otherwise
  with a `PROBLEM` 500 `internal-error` with a null `detail`, as for a handler that fails (OT-SES-410): a handler that
  returns without its response did not answer. When the client direction has not ended, the server then sends
  `STOP_SENDING` `cancel` (OT-SES-332), because nothing reads it any more. A direction that already has its terminal frame,
  from the handler or from the protocol layer (a 400 of OT-SES-341, a 413), and a stream that was reset, are over, and the
  server writes nothing to them (OT-SES-330, OT-SES-501). This rule is for the handlers of the call shapes of section 5.3:
  the stream of a record hub's `Open` that the hub stops before the record ceased to exist is answered `PROBLEM` 500
  `internal-error` (OT-SES-704 lets nothing else end it), and the client channel ends as section 8 says. A handler that
  fails is OT-SES-410. A handler that the server itself cancelled is ended by the rule that cancelled it: the re-judge of
  OT-SES-253 and OT-SES-259 writes its `PROBLEM` 403 after the return, and this rule writes nothing. (Point P109.)

### 5.5 Faults on an operation stream

- **OT-SES-340.** A server that refuses a frame of an operation stream under section 3 (`non-shortest`, `under-read`,
  `frame-length`, `unknown-frame`, `frame-order`, `missing-end`) MUST reset the stream with `frame-error`, and one with
  `frame-too-large` with `too-large`, per OT-SES-500. A frame-level refusal never becomes a `PROBLEM`: the frame
  boundaries are lost. The one exception is a client `MESSAGE` or `DATA` refused from its length header for the operation's
  message limit (OT-SES-314), or a frame refused so for its `clientStreamLimit` (OT-SES-355): the server direction is
  intact, so the server answers on it with a `PROBLEM` 413
  `payload-too-large` and sends `STOP_SENDING` with `too-large` per OT-SES-500 (on the WebSocket, a `RESET` with
  `too-large` after the `PROBLEM`). Every other `frame-too-large` (an `OPEN`, a control frame) is the reset or close of
  this rule.
- **OT-SES-341.** A server that refuses the value inside a well-formed `OPEN` or `MESSAGE` under `protocol.md` section 4
  MUST answer a `PROBLEM` 400 `invalid-data` whose `detail` is the reason code of section 4 (`wrong-type`,
  `missing-member`, ...) and nothing else. It judges the value when it has read the frame, not when the call ends,
  and after the charge of the message (OT-SES-353) has fitted the budget: a `MESSAGE` of a client stream, a duplex, a
  `file-download` or a `file-upload` whose value is refused is answered at once, before the client's `END`, and a
  `MESSAGE` with an empty payload is refused so (`under-read`: no value is empty).
- **OT-SES-342.** A client that refuses a frame or a value from the server MUST reset the still-open direction(s) with
  `frame-error` (`too-large` for `frame-too-large`) per OT-SES-500 when the stream is not already over (except as
  stated below for WebSocket message-level faults of OT-SES-900 and WebTransport receive streams in `Data Recvd` or
  `Data Read`), and MUST report the call failed with the reason. Under OT-SES-333, the client direction has ended on
  the WebSocket once its terminal frame has started to be written (OT-SES-920), and on WebTransport once its terminal
  frame and FIN have been handed to the transport for sending (without waiting for peer acknowledgement, matching
  OT-SES-223 and OT-SES-920). A refused frame counts as the terminal frame of the server direction only when it has
  passed the framing checks of OT-SES-106 through its full payload bytes (`type` is `END` or `PROBLEM`, shortest
  `length`, fixed length 0 for `END`, within the size limit, and full payload bytes received; so the refusal is, for
  example, of OT-SES-320 frame order, payload decoding under `protocol.md` section 4, OT-SES-401, OT-SES-412, or
  record-hub completion rules OT-SES-700 and OT-SES-704). A frame rejected earlier at the framing layer
  (`unknown-frame`, `frame-order` for a type this transport does not carry, `non-shortest`, `frame-length`,
  `frame-too-large`, `under-read`), a non-terminal frame, or a FIN without a terminal frame (`missing-end`, OT-SES-331)
  does not end the server direction, so the stream is not over; on the WebSocket, message-level faults of OT-SES-900
  still close the session (`protocol-violation`) instead of resetting only the stream, and other refusals on a stream
  that is not over reset the stream with `frame-error` (`too-large` for `frame-too-large`). When refusing a well-framed
  terminal frame, the server direction has ended on the WebSocket when that frame is read, and on WebTransport only if
  the server's FIN has already been received alongside or with that frame (OT-SES-330). On WebTransport, the client
  checks any already-received or buffered FIN without blocking and MUST NOT block waiting for a FIN that has not
  arrived. When the stream is not over on WebTransport, the client MUST send `RESET_STREAM` when the client's send
  direction is open and MUST NOT send `RESET_STREAM` when its send direction has already ended; when the server
  direction has not ended, the client MUST send `STOP_SENDING` (`frame-error`, or `too-large` for `frame-too-large`,
  OT-SES-500) while the QUIC receive stream is in `Recv` or `Size Known` (FIN and all preceding bytes have not already
  been received), whereas once the QUIC receive stream is in `Data Recvd` or `Data Read` (FIN and all preceding bytes
  have already been received) for any unended server direction refused in that state (for example, `under-read`,
  `missing-end` of OT-SES-331, a framing-layer fault accompanied by FIN, or a refused non-terminal frame accompanied by
  FIN), RFC 9000 section 3.5 treats `STOP_SENDING` as unnecessary, so a conforming implementation MAY omit wire
  `STOP_SENDING` (and request a local read-abort if applicable; if emitted, it MUST carry the refusal's reset code).
  When the server direction has ended (a well-framed terminal frame with FIN already received) while the client
  direction is still open, the client MUST NOT send `STOP_SENDING` (OT-SES-500) and MUST send `RESET_STREAM`. When both
  directions have ended, the stream is already over and there is nothing to reset: the client MUST NOT write a `RESET`
  (or, on WebTransport, send `RESET_STREAM` or `STOP_SENDING`, OT-SES-500); it reports the call failed with the reason
  and writes nothing. On the WebSocket a receiver still drops a `RESET` for an id that is over (OT-SES-922), because,
  for example, a client `cancel` or an earlier reset can race the end of a call on the wire, not because a client
  refusing a frame on an already-over stream may send one. A runner of the conformance scenarios fails on a client
  `RESET` (or, on WebTransport, `RESET_STREAM` or `STOP_SENDING`) for a stream that is already over where the scenario
  lists none. (Point P134, option (c).)
- **OT-SES-343 (a client that cannot encode).** A client encodes the parameters of a call and, for a `unary`, a
  `server-stream` or a `file-download`, its request before it opens a stream; when either cannot be encoded (a value
  that `protocol.md` section 4 refuses to write, such as a `uri` with a space) it opens no stream, writes no `OPEN`, and
  reports the call failed with the reason of the write refusal (OT-WIRE-006). A client that cannot encode a later `MESSAGE` of a
  `client-stream` or a `duplex`, which the call being open allows, writes nothing of it, resets the stream with `cancel`,
  the code of a sender that gives up the call (section 7.1), reads the server direction no further (OT-SES-501) and
  reports the call failed with the reason. The one stream that stays usable is the patch of an open record: a patch that
  cannot be encoded is refused to the application, nothing is written and the stream goes on (OT-SES-702). (Point P110.)
  A client of a `file-upload` opens no stream, writes no `OPEN` and reports the call failed with the reason when its
  `request`, or the `head` of its first file, cannot be written (including a `contentType` the operation does not list,
  a `fileName` that OT-SES-113 refuses, or a negative `contentLength`). Any later failure of a file (an empty
  `DATA`, a `contentType` the operation does not list, a refused `fileName`, a negative `contentLength`, or an
  application source that ends short of or runs past its `contentLength` or fails while reading a file) writes nothing
  of the offending frame (the chunk that would pass `contentLength` is not written), resets the stream with `cancel` and
  never sends `END` for that call; on REST the client aborts the HTTP request so that its body never looks complete.
  In both cases the client reports the call failed with the reason of the write refusal (`protocol.md` section 4,
  OT-WIRE-006), `unsupported-media-type` for a `contentType` the operation does not list, a closed file detail code of
  OT-SES-325 (`invalid-utf8`, `file-name-length`, `file-name-character` or `file-name-reserved` for a refused `fileName`,
  `empty-data` for an empty `DATA`, `negative-length` for a negative `contentLength`, `file-too-short` for a source that
  ends short of its `contentLength`, or `file-too-long` for a source that runs past its `contentLength`), or the source's own failure when
  the application source itself fails. When more than one of these faults applies, a path parameter that cannot be
  encoded is reported before the `request` and the first `head`, and when both the `request` and the first `head`
  cannot be written or a `head` has more than one of these faults, the client reports the first in the order of the
  rows of OT-SES-325.

### 5.6 Ordering and flow control

- **OT-SES-350.** The frames of one direction arrive in the order they were sent. Nothing orders frames of different
  streams, and a server MAY run calls of one hub concurrently. A client that needs an order between two calls waits for
  the first to end.
- **OT-SES-351.** On WebTransport the only flow control is QUIC's (stream and connection credit). A receiver applies
  backpressure by not reading; a sender MUST NOT buffer without bound for a peer that does not read. On the WebSocket
  section 11.4 applies.
- **OT-SES-352.** A client MUST NOT poll: a value that changes is delivered by a stream that stays open (a server stream,
  a duplex, a record hub or the client channel), never by repeating a call on a timer.
- **OT-SES-353 (what a server holds for a message).** A server charges every `MESSAGE` that a client sends, and the
  payload of every `OPEN`, to the per-session byte budget (section 12) at its payload plus 64 bytes for each value in
  it, counted by the walk of OT-SES-354, on every session transport. A `DATA` holds no value and is not walked: its
  charge is its payload plus 64 bytes, and everything else this rule says of a message holds for it. The charge is taken when the frame has been read,
  from its bytes, before the value is decoded and before it is judged (OT-SES-106, OT-SES-341), and it replaces the
  charge of the frame in the receive queue (OT-SES-930) and is not added to it. It lasts until the message is refused,
  or handed to the handler, or, when the server keeps the messages of a call for its application (the collection of a
  client stream before the handler runs, whether it keeps the value decoded or the payload bytes to decode again),
  until the call ends. So what the server holds for a message until it hands it over, decoded or not, is paid for at
  every moment and never only at the client's `END`, and a message that is one value of a hostile size cannot be decoded
  for free; what a handler keeps afterwards is the application's. A message whose charge passes the budget closes the
  session (`overloaded`) whether or not its value would be refused, a value deeper than 64 levels (OT-WIRE-600)
  included: no `PROBLEM` is written for it. A message that fits and whose value is refused (OT-SES-341) is released
  before the `PROBLEM` is queued, and the `PROBLEM` is charged as any frame a side holds to send (OT-SES-930). A REST
  request has no session and no per-session budget: its body is bounded by the limits of section 12. (Points P99 and
  P133.)
- **OT-SES-354 (the walk).** The walk reads the payload token by token and counts the values that its token stream
  opens, without building any of them. On MessagePack every token counts one: a `nil`, a boolean, a number, a string, a
  binary, an extension, an array (its items are read next) and a map (each key and each value is read next, so a map
  entry counts two); the walk keeps one count of the tokens still to read and no state per level. On JSON every value of
  RFC 8259 counts one and so does every member name; whitespace, `,` and `:` count nothing; a string is read to its
  closing quote, a backslash skipping the byte after it; a number or a literal is read to the next whitespace, `,`, `:`,
  `]` or `}`; the walk keeps one integer, the depth of the open `[` and `{`. A token counts from its first byte, so a
  token that the payload ends inside counts. The walk stops at the end of the top-level value (the bytes after it count
  nothing), at a byte that no token starts (`c1` on MessagePack; on JSON a byte that is not whitespace, a separator, a
  bracket, a quote, `-`, a digit, `t`, `f` or `n`, and a closer at depth zero), and when the
  payload ends; the values counted until then are charged. An empty payload counts nothing. A walk MAY stop as soon as
  the charge passes what is left of the budget. `conformance/session/message-values.json` holds the counts of
  payloads for each codec, the cut and the refused ones included. (Point P133.)
- **OT-SES-355 (the size of a client stream).** A server MUST bound the frames that a client sends for one call of a
  `client-stream` by the server option `clientStreamLimit`, 64 MiB (67,108,864 bytes) by default, on every transport. An
  operation may have a value of its own. The value MUST be greater than zero, and a server MUST refuse any other before
  it serves. Counted are the bytes of every frame of the client direction after the `OPEN`, the header and the payload,
  the `END` included and the stream id of the WebSocket not: on REST that is the length of the body. A total equal to
  the limit is allowed. The frame whose length header takes the total past it is refused before its payload is read, as
  one over the message limit is (OT-SES-340): `PROBLEM` 413 `payload-too-large` and `STOP_SENDING` `too-large`, and on
  REST 413. What a server keeps of the messages on a session is still charged to the per-session byte budget
  (OT-SES-353), which a stream that is collected before its handler runs reaches first at the defaults. (Point P146.)

## 6. Problems

### 6.1 The problem object

- **OT-SES-400.** A `PROBLEM` carries one `Problem` (section 3.3), the RFC 9457 problem details of this protocol:
  `type` an absolute URI, `title` a short text, `status` the HTTP status, `detail` a text or null, `errors` a list (empty
  unless the problem is a validation problem) of `ProblemError`, whose `path` is a JSON Pointer (RFC 6901) into the JSON
  form of the request value (`/items/0/title`; the empty string is the whole value) and whose `message` is a text for
  the user.
- **OT-SES-401.** `status` MUST be one of 400, 401, 403, 404, 405, 409, 413, 422, 429, 500 and 503. A client MUST refuse a
  `PROBLEM` with another status as it refuses any value (OT-SES-342, reason `range`; when the stream is already over,
  the client writes no reset).
- **OT-SES-402.** A server MUST NOT put a stack trace, an exception message, a file path, a store key, a token or a
  peer-supplied text other than the request's own member path into any field of a problem.
- **OT-SES-403 (what a client reports).** A `PROBLEM` ends the call it answers (OT-SES-330). For every shape of call (a
  unary, a server stream before its first message and after it, a client stream, a duplex, a `file-download`, a
  `file-upload`, the opening of a record and the stream of an open record), a client that reads a `PROBLEM` reports that
  call failed with the problem it read, and its
  application can observe `status`, `type`, `title`, `detail` and `errors` exactly as received, in the form its language
  gives (a type, a record, an exception: that form is the language's). A client decides on `status` and `type` (to obtain
  a new token on 401, to report a missing role on 403), never on a text. A `PROBLEM` that the client cannot read is
  refused like any frame (OT-SES-342): when the stream is not already over, it resets the still-open direction(s) with
  `frame-error` (`too-large` for `frame-too-large`, subject to the WebSocket OT-SES-900 and WebTransport `Data Recvd` /
  `Data Read` rules of OT-SES-342), and otherwise the client writes no reset; the call is reported failed with the
  reason, and so is one whose `status` is not one of OT-SES-401 (`range`). A `PROBLEM` 503 `client-too-slow` ends the client channel and the
  client opens it again (OT-SES-613), as it does when the server resets the channel `internal-error` (the client cannot tell the
  cause; one is OT-SES-944).
- **OT-SES-404 (the text of a problem is untrusted).** `title`, `detail`, `errors[].message`, `errors[].path` and `type` are
  text of the peer, up to the 64 KiB of the `PROBLEM` limit, and a client MUST treat every one of them as untrusted: it
  never dereferences `type`, it writes none of them into a log line or a terminal except escaped (section 14 lists the characters), into any other
  document only with the escaping that the format of that document requires, and it MAY shorten them for display. The text a client composes itself
  about a failed call, an exception message or a log line, holds the status and, when `type` is
  `https://opentransport.dev/problems/` followed by a code of the table of section 6.2 (or, for a problem the client built itself, a local code of
  OT-SES-412), that code, and holds no `title`,
  `detail`, message, path or other `type`. There is no character or length rule for these fields on the wire: OT-SES-402
  binds servers, and an application problem's text is the application's. (Point P98.)

### 6.2 Protocol problems and application problems

The protocol's own problems have `type` `https://opentransport.dev/problems/<code>` and `title` exactly `<code>`:

| Code | Status | When |
| --- | --- | --- |
| `invalid-data` | 400 | a value refused under `protocol.md` section 4 (`detail` is the reason code); a REST body or parameter in another form |
| `unsupported-media-type` | 400 | a REST `Content-Type`, `Accept`, `Content-Encoding` or `Content-Transfer-Encoding` that section 10 does not allow; a file `head` whose `contentType` the operation does not list (OT-SES-325) |
| `query-not-allowed` | 400 | a REST request with a query string |
| `token-in-url` | 400 | a REST request whose query names `access_token` |
| `unauthenticated` | 401 | no token, or a refused token (REST; the control stream before a close; a refused `REFRESH`) |
| `subject-changed` | 403 | a `REFRESH` whose token names another subject (OT-SES-254) |
| `forbidden` | 403 | the principal holds no role of the operation (OT-SES-312) |
| `unknown-operation` | 404 | the key or REST path names no operation of the service on this transport |
| `record-not-found` | 404 | a record hub's `Open` of an id that does not exist (OT-SES-700) |
| `not-allowed` | 405 | an `OPEN` of a `push`; a REST request for an operation that does not list `rest` (a duplex, a push, a session-only operation of a hub) or for a client channel, or with another method |
| `client-already-open` | 409 | a second client channel of a hub on one session |
| `stale-credential` | 409 | a `REFRESH` whose expiry is not later than the session's (OT-SES-252) |
| `payload-too-large` | 413 | a message above the operation's limit; a client stream above its `clientStreamLimit` (OT-SES-355); a file (`file-too-large`), or all files of an upload (`files-too-large`), above the limits of the operation's `file` (OT-SES-325); the header fields (`part-headers-too-large`), the preamble (`preamble-too-large`), the epilogue (`epilogue-too-large`) or a delimiter line (`delimiter-too-long`) of a `multipart/form-data` body above the limits of OT-SES-816 |
| `validation` | 422 | the request failed validation; `errors` names each member |
| `too-many-calls` | 429 | the server's rate limit for the principal or the session or, for a caller with neither (a REST call with no token to an anonymous operation), for the key the server limits by, such as the client address |
| `internal-error` | 500 | the server failed; `detail` is null |
| `client-too-slow` | 503 | a client channel the client did not read fast enough (section 8.3) |
| `unavailable` | 503 | the server cannot take the call now (a dependency is down, it is draining a REST request, or a file transfer on REST made no progress before its status, OT-SES-329, or the request body came in below the minimum rate, OT-SES-336, OT-SES-510, or a REST request passes its request timeout, OT-SES-825) |

- **OT-SES-410.** A server MAY answer any operation with a protocol problem. An application problem (one the handler
  raises) MUST have a status the operation lists in `problems` (OT-CAT-063); a handler that raises another status, or a
  problem whose `type` is reserved by OT-SES-412, or fails, is answered with 500 `internal-error`. An application problem has a `type` the application chooses (an absolute
  URI, or `about:blank`) and the `title` that goes with it.
- **OT-SES-411.** A problem has the same members, values and status on every transport: a `PROBLEM` frame on a session,
  the response body of a REST call (section 10.5), and a `PROBLEM` in a REST stream body.
- **OT-SES-412 (local problems).** A client MAY build a `Problem` itself for the two failures below, and for no other
  failure, so that a failed refresh has one form whether a server refused it or not. A local problem is never written
  to a transport. It has the `type` `https://opentransport.dev/problems/<code>`, the `title` exactly `<code>`, a null
  `detail` and an empty `errors`, and its code is `token-provider-failed` (503; the token provider failed on an
  automatic refresh, OT-SES-263) or `connection-lost` (503; an automatic refresh met a lost connection, OT-SES-264).
  Nothing of the exception of the provider or of the error of the transport is in it (OT-SES-402 binds the client
  here). A server never sends either code, so the two `type` values `https://opentransport.dev/problems/token-provider-failed`
  and `https://opentransport.dev/problems/connection-lost` are reserved, and every comparison with them is byte for byte
  on `type` (as OT-SES-301 compares keys), whatever the `status`, `title` and other members of the problem, and never as
  a parsed URI: another case, a fragment or a trailing path is another type. A client MUST refuse a `PROBLEM` whose
  `type` is reserved as it refuses a status outside OT-SES-401 (OT-SES-403, reason `range`): a `PROBLEM` on the control
  stream closes the session `protocol-violation`, and a `refreshAuthentication()` that awaits that answer fails with the
  report of the closed session (`protocol-violation`), while an automatic refresh reports `authenticationRefreshFailed`
  once with the closed session and no problem, and the schedule of OT-SES-263 ends with the session; a `PROBLEM` on an
  operation stream resets the stream `frame-error` when it is not already over (otherwise the client writes no reset,
  OT-SES-342) and the call is reported failed
  with the reason. A client never gives
  its application a local problem that a peer wrote. A server MUST answer with 500 `internal-error` (OT-SES-410) a
  handler's problem whose `type` is reserved. The table above lists the problems that a server sends and so does not
  hold them. (Point P128.)

## 7. Cancellation, resets and deadlines

### 7.1 Stream reset codes

| Code | Name | Sent when |
| --- | --- | --- |
| 0 | `cancel` | the sender gives up the call: a client cancel or deadline, a side that will not read further (OT-SES-332) |
| 1 | `refused` | the server did not process the stream: before readiness (OT-SES-223), after `DRAIN` (OT-SES-230), over the stream cap (section 12) |
| 2 | `frame-error` | a frame or value refusal (OT-SES-340, 342) |
| 3 | `too-large` | a frame longer than the receiver's limit (OT-SES-101) |
| 4 | `timeout` | a server read deadline (OT-SES-510), a file transfer that made no progress (OT-SES-329), an upload or a started frame below the minimum rate (OT-SES-336, OT-SES-510), a `MESSAGE` that was not taken by its deadline (OT-SES-946), or a call whose peer takes less than the minimum rate (OT-SES-947) |
| 5 | `overloaded` | a buffer cap of the stream (section 11.4, section 12) |
| 6 | `internal-error` | the sender cannot go on and cannot send a `PROBLEM`, including a re-judge whose deadline passed (OT-SES-259) or a terminal frame that the transport did not take by its deadline (OT-SES-944) |

- **OT-SES-500.** On WebTransport a reset is `RESET_STREAM` and `STOP_SENDING` with the WebTransport application error
  code of the table (both, unless a direction already ended); on the WebSocket it is a `RESET` frame (section 11.3). On
  WebTransport, when a side's QUIC receive stream is in `Data Recvd` or `Data Read` (FIN and all preceding bytes already
  received) while the peer direction has not ended (no well-framed protocol terminal frame read with FIN, OT-SES-330,
  OT-SES-333), it MAY omit wire `STOP_SENDING` (requesting a local read-abort if applicable) per RFC 9000 section 3.5,
  and if emitted it MUST carry the reset code (while `RESET_STREAM` remains required if the send direction is open).
  The codes are 0 to 255 on every draft. A receiver MUST treat a code the table does not hold as `internal-error`.
- **OT-SES-501.** A reset ends the stream; no terminal frame follows it, and the receiver MUST NOT expect one. A server
  that receives a client's `cancel` MUST stop the handler of that call.
- **OT-SES-502.** A client MAY repeat a call without risk only when its stream was reset with `refused`: the server
  promises it did not run. Every other end of a call that did not deliver an answer leaves its effect unknown
  (section 13). An intermediary (a proxy) MUST NOT send `refused` for a stream it has forwarded, so the promise holds
  through it.

### 7.2 Deadlines

- **OT-SES-510.** No deadline travels on the wire. A client that gives up on a call resets it with `cancel` and reports a
  timeout itself. A server MUST reset a stream with `timeout` when a whole `OPEN` has not arrived 10 s after the stream
  opened, on the WebSocket 10 s after the first byte of the message that holds it. On REST the time to wait for the
  request line and the header fields is the host's own. The time between two frames of a stream is not limited, except
  on a `file-upload` and a `file-download` (OT-SES-329, OT-SES-336), in the request of a call with a single request, and
  on a REST `client-stream`.
  - **A single request.** For a `unary`, a `server-stream` and a `file-download` the server reads the client direction
    to its `END` before the handler runs (OT-SES-321), so a client that opens such a call and does not send the rest
    would hold an operation slot for nothing. A server MUST judge the whole request of such a call by the minimum rate
    of OT-SES-336, from the moment it has read the `OPEN` until it has read the `END`: the bytes are those of every
    frame after the `OPEN`, and time in which no frame has begun counts too. On the WebSocket, time in which a message of
    another open stream is arriving on the connection (never a stream that has been reset or is over) is tentatively not
    counted while that message is in flight, capped at `n / minimumUploadRate` for each such message; the tentative
    exclusion ends and settles when the message finishes or when its stream is reset before the message finishes,
    whichever comes first, charging `max(0, elapsed - n / minimumUploadRate)` (computed from the `elapsed` time and `n`
    bytes accumulated while the stream was open) against every waiting upload and single request (OT-SES-336). That is
    what a REST body is held to. A `client-stream`, a `duplex` and a
    client channel are not
    judged so, because their client may have nothing to send.
  - **A started frame at the server.** A server MUST also end a call when a frame of it, other than the `OPEN`, has
    begun to arrive and its bytes come in below the minimum rate of OT-SES-336: `minimumUploadRate` over the last 20 s,
    first judged once `minimumUploadRateAfter` has been counted. Each frame is judged by itself, from its first byte
    until it is whole (on the WebSocket the frame's clock starts on the first byte of the WebSocket message, while the
    counted bytes remain the frame header and payload excluding the WebSocket stream id), and only the time in which
    the server waits for the client counts, as that rule says. No other
    limit holds on how long a frame takes, so a large message on a slow link is not cut off. The frames of a
    `file-upload` and of a single request are not judged so by the server: the upload and the request are judged as a
    whole.
  - **A started frame at the client.** A client MUST judge every frame that it receives on a session, those of a
    `file-download` too, as OT-SES-947 does, with `minimumResponseRate` and `minimumResponseRateAfter` (and the same
    bounds) in its own limits (OT-SES-952): counted are the bytes of the frame header and payload, excluding the
    WebSocket stream id, in 14,400-byte parts (only the last part of the frame being smaller), with the `due` formula of
    OT-SES-947 counted within the frame and at most 273 s in hand. On the clock excluding `OT-SES-931` client pause time,
    for part 1 `now` is when the frame's first byte is read (`previousDue = now`, and on the WebSocket on the first byte
    of the WebSocket message, while the counted bytes remain the frame header and payload excluding the WebSocket stream
    id), and for each subsequent part `now` is
    when the previous part's last byte was read; a part is judged when its last byte has been read, and the frame is
    below the rate when a part completes after `due`. A frame whose current part does not complete ends after the
    no-progress deadline: `fileNoProgressTimeout` for a frame of a `file-download`, `messageWriteDeadline` otherwise
    (60 s each by default, with the same bounds in the client's limits), counted from the frame's first byte (on the
    WebSocket, from the first byte of the WebSocket message, excluding
    `OT-SES-931` client pause time) and restarted only when a 14,400-byte part completes, never on individual bytes. No
    other limit holds on how long a frame takes.
  - **A REST body.** A body of one value is the one `MESSAGE` it stands for and begins when the server has accepted the
    request. A body of frames is judged frame by frame, as on a session. Because REST has no keep-alive pings, a server
    MUST also end a REST `client-stream` when no byte has been read from its request body for 60 s (fixed, counted from
    when the server accepted the request or read the last byte, and only while the server waits for the client, not while
    the handler has not taken what it could take).
  - **The end.** On a session the server cancels the handler and resets the stream with `timeout`; a client gives up the
    call, so it resets the stream with `cancel` and reports a timeout itself. For a frame of the control stream, which
    is never reset alone, either side closes the session `protocol-violation` (OT-SES-202). A frame of the handshake is
    not judged by this rule: the budgets of OT-SES-222 and OT-SES-228 bound it. On REST the
    answer is 503 `unavailable`, or the abort of the response after the status, as OT-SES-329 says. On the WebSocket the
    rest of the message is still on the wire and holds up every other stream: OT-SES-940 ends the connection when it
    does not come. (Point P146.)

## 8. Hubs

### 8.1 A hub on a session

- **OT-SES-600.** A hub's state lives for one session: a server MUST NOT share a hub instance between sessions, and the
  instance ends when the session does. Nothing on the wire joins a hub: the first call to it, or the client channel,
  starts it. On REST a hub's state lives for one request (section 10.6).
- **OT-SES-601.** Groups, routing and membership are server-side. No frame names a group, a connection or a user, and no
  operation lets a client join a group; a server MUST decide membership from the principal and its own checks.

### 8.2 The client channel and `push`

- **OT-SES-610.** A client that uses a hub with `push` operations opens the hub's client channel right after its session
  is ready: `OPEN` with the key `<hub path>/client` (where `<hub path>` is `join(service.pattern, hub.pattern)`) and no
  parameters, then `END`.
- **OT-SES-611.** The server sends each server-to-client call as one `PUSH` whose `operation` is the key of a `push`
  operation of that hub and whose `value` is of that operation's `response` type, in the order the hub sent them. A `push` has no `request` and a client sends nothing per call (`catalog.md` OT-CAT-060, point P60). A client MUST refuse a `PUSH` whose `operation` is
  not a `push` operation of that hub by resetting the channel with `frame-error`.
- **OT-SES-612.** A hub has at most one open client channel per session: an `OPEN` of it while one is open is 409
  `client-already-open`. Once a channel has fully ended (a terminal frame and FIN both ways, or a reset), the client MAY
  open it again on the same session; the new channel carries only the calls sent after it opened, and the client
  reloads what it shows, as after a reconnect. An `OPEN` refused with 403, 404, 429 or 500 opened nothing. The hub's effective
  `security.roles` (its own, else its service's, else `[]`; never `null`, because a hub whose effective `roles` is `null`
  declares no `push` and so has no client channel: 404 `unknown-operation`, OT-SES-310, `catalog.md` OT-CAT-120) apply:
  an empty `[]` denies all authenticated
  callers with 403 `forbidden` (an anonymous session is 401 `unauthenticated` at OT-SES-316 before OT-SES-312 runs).
- **OT-SES-613.** A server MUST NOT drop a call from a client channel that stays open. A channel takes calls only from the
  moment the server has read its `END` (OT-SES-610) and the channel has opened (every step of section 5.2 let it through,
  OT-SES-317 included), whichever is later: a call the hub sends before that moment is not a call of the channel: it is not queued and never sent,
  the hub is told it was not accepted (how is an implementation matter), and "after it opened" in OT-SES-612 means after
  that moment. A call the channel takes is queued from the moment the hub sends it until the transport has accepted its
  last byte for sending (with send buffering on, until the send buffer has accepted that byte, OT-SES-945); those queued
  bytes count toward the 1,024-call and 4 MiB channel limits and toward the per-session byte budget. Bytes the send
  buffer still holds after that acceptance are outside both limits (section 12). A server MUST NOT hand the transport
  more bytes of a channel than the stream's flow-control credit allows (with send buffering, than the send buffer takes,
  OT-SES-945), so that a client that does not read makes the queue grow. A server whose
  queue for a channel reaches 1,024 calls or 4 MiB of payload, whichever comes first (a server may set lower limits,
  never higher), MUST end the channel with `PROBLEM` 503 `client-too-slow` after the calls already queued, or, when that `PROBLEM` is not
  taken by the deadline of OT-SES-944, counted from the moment the queue reached its limit, with a reset `internal-error`; the
  client opens the channel again (OT-SES-612) and reloads what it shows, after either end. The queues of a session's channels count toward the
  bytes buffered per session (section 12). A call the server cannot write at all (above the message limit, too deep) is
  refused to the hub that sends it, never queued. The channel ends with `END` when the hub ends while the session stays
  (a drain).
- **OT-SES-614.** Calls to one client from one sender arrive in the order sent. Nothing orders a `PUSH` against the
  messages of another stream.

## 9. Record hubs

A record hub is the hub of `catalog.md` 8.3: `record: {type, patch}` and an operation `Open`, a `duplex` (design locks D7
and D19). A record is upserted: a null id creates, a set id opens (point P61). So the record's id is not a path
parameter: the parameters object of `Open` is the protocol object `RecordOpen { id: nullable<uuid> }` whatever the
catalog declares, and the operation key is `Open`'s composed path as always. Format 1.0 of the catalog still gives `Open`
the path parameter `id` (OT-CAT-080), so its key holds the placeholder (`v1/boards/open/{id}`) and `RecordOpen.id` stands
in that parameter's place, nullable; the catalog change of point P61 removes the parameter, and the key then has none.

- **OT-SES-700.** After `OPEN`, the server's first `MESSAGE` MUST be the record (the record type, or its case of the
  response union). With a null `id` the server creates a new record, assigns its id, and sends it first. With an `id`
  it sends the record with that id as it is; a record that does not exist, or that the principal may not read, is a
  `PROBLEM` 404 `record-not-found` instead (one answer, so that a refusal reveals nothing), and no record follows. A
  creation the principal may not make is a `PROBLEM` 403 `forbidden`. The first message is the record as the hub read it
  for this `OPEN`, whatever happens to the record while the hub is still opening it: a change published during the open
  follows that message in order (OT-SES-701) and a deletion published during it follows as OT-SES-704 says, so the open
  loses neither; and an `OPEN` the hub refuses ends with its `PROBLEM` and nothing before it, a change or a deletion
  published meanwhile included: a refusal reveals nothing about the record (point P101).
- **OT-SES-701.** After the first message, the server MUST send the whole record again after every change to it, by any
  writer, the client's own changes included, in the order the changes were made. It never sends a partial record. It
  may skip a state when it sends a later one instead, so a slow reader costs one pending record.
- **OT-SES-702.** Each client `MESSAGE` is a value of the operation's `request`: the patch type, or a case of the request
  union (a patch, or another action the union declares, such as a deletion). The server applies them in the order
  received, and authorizes each with the session's principal at the moment it applies it (so after a `REFRESH`, the new
  one, OT-SES-253). Concurrent writers are last-writer-wins: this version carries no record version (point P62). A
  patch with absolute values loses a concurrent change of the same member, so a hub that counts (votes, stock) declares
  intent cases in its request union (`increment`) instead of absolute members.
- **OT-SES-703.** A server that refuses a client message either sends the refusal as a case of the response union, when
  the union declares one, and keeps the stream open, or ends the stream with a `PROBLEM` (400, 403, 409 for a conflict
  with the record's state, 422 for validation); the client then opens the record again, and the first message
  resynchronises it.
- **OT-SES-704.** When the record ceases to exist the server MUST send the response union's case for that, if it declares
  one, and then `END`. Nothing else ends the server direction except a `PROBLEM`, a reset and the session's end.
- **OT-SES-705.** A client stops following a record by resetting the stream with `cancel`. Its `END` only says it sends no
  more changes; the server direction goes on. A client whose application stops listening to the changes (it cancels a
  wait, it cancels a subscription, it stops consuming) has not stopped following: the client keeps the stream open and
  does not reset it. While the application does not consume, the client MAY stop reading the stream, so that the server
  holds the one pending record of OT-SES-701, or MAY read on and keep only the latest record, and either is the whole cost
  of a paused or abandoned handle until the application ends it. (Point P102.)
- **OT-SES-706.** The id of a record the server creates is the server's: a client never chooses it, and a set `id` that
  does not exist never creates (404, OT-SES-700).

## 10. REST projection

### 10.1 Which operations

- **OT-SES-800.** Every operation that lists `rest` is reachable as `<method> <base>/<path>`: `<method>` the catalog's,
  `<base>` the deployment's base URL, `<path>` the composed path with every `{name}` replaced by the parameter's text
  (10.2). The path and the method of a request select an operation in three steps:
  1. The candidates are all composed paths and client channel routes that match the raw request path, before any
     percent-decoding: the segment count is the same, a literal segment matches byte for byte with no case folding, and
     a placeholder matches any non-empty segment whatever the parameter's kind (a refused parameter is the 400 of step 6
     of OT-SES-803, never another route). The client channel routes are `<hub path>/client` of every hub, whether or
     not it declares a `push`, and every path below it (`<hub path>/client/...`), as `catalog.md` OT-CAT-061 reserves
     them. A path below `<hub path>/client` is a candidate whatever its segment count, the one exception to the equal
     count, so it hides a placeholder route such as `{name}/detail`. A service's session mount (`<mount>`) and its
     `-ws` route (`<mount>-ws`) are judged by OT-SES-001 and are never REST candidates.
  2. Of two candidates, the one with the literal at the first segment at which they differ ranks first.
  3. The candidates are walked in that order. A path of an operation that does not list `rest` (a `duplex`, a `push`,
     or a session-only operation of a hub, `catalog.md` OT-CAT-061), or a client channel route, ends the search: it has
     no method and hides every candidate after it. Otherwise the first REST operation whose method equals the request
     method byte for byte is selected.

  A request without a candidate is 404 `unknown-operation`. A request with candidates and no selection is 405
  `not-allowed` in `application/problem+json`, with an `Allow` header that lists the methods of the operations the
  search passed, each once, in ascending byte order, joined by `", "` (the header is omitted if the search passed
  none). A CORS preflight (`OPTIONS` with `Access-Control-Request-Method`) is selected by the method that header names
  (OT-SES-832). Any other `OPTIONS`, and `HEAD`, on a path with a candidate is 405 `not-allowed`; without one it is
  404 `unknown-operation`. Neither is ever listed in `Allow`.
- **OT-SES-803 (judging order).** A server MUST judge a REST request in this order and answer the first refusal:
  1. the path and the method select an operation (OT-SES-800): 404 `unknown-operation` when no route matches the path,
     405 `not-allowed` when one does and no operation is selected; a preflight is selected by the method it asks for and
     goes to OT-SES-832 here;
  2. the query: one that names `access_token` is 400 `token-in-url`, any other query 400 `query-not-allowed`;
  3. the origin of a cross-origin browser request (OT-SES-832): 403 `forbidden`;
  4. the credentials (OT-SES-830): 401 `unauthenticated` (including for effective `security.roles` equal to `[]` when no
     token is supplied, before step 7 runs OT-SES-312);
  5. the media types (OT-SES-810, 811, for a `file-download` 813, and for a `file-upload` 814 to 816): 400 `unsupported-media-type`;
  6. the path parameters (OT-SES-801): 400 `invalid-data`;
  7. the roles (OT-SES-312): 403 `forbidden`;
  8. drain: if the host is draining (OT-SES-005), 503 `unavailable` (`detail` null);
  9. the optional per-call rate limit (OT-SES-317, before the body is read and before the handler runs; bounded by
     `rateLimitTimeout`, default 20 ms, 0 disables it; `failureModeDeny` default `false`): 429 `too-many-calls`
     (`detail` null) on denial; on a timeout or any check failure, lets the call through when `failureModeDeny` is
     `false` or answers 500 `internal-error` (`detail` null, no exception text on the wire) when `failureModeDeny` is
     `true`; if the host starts draining while the check runs and the call is let through, it checks drain again before
     step 10 and answers 503 `unavailable`; if OT-SES-824 ends the call while the check runs, it is answered 401 at
     once, without waiting for the check, whose later result is discarded; if OT-SES-825 ends the call while the check
     runs, it is answered 503 `unavailable` at once the same way;
  10. the body (OT-SES-810, 812, the message limit, and for a `file-upload` OT-SES-815, 816 and the judging of OT-SES-325): 400
      `invalid-data`, 400 `unsupported-media-type`, 413 `payload-too-large`;
  11. validation: 422 `validation`; then the handler.

### 10.2 Path parameters

- **OT-SES-801.** A parameter's text is its canonical text of `protocol.md` section 4 (integers OT-WIRE-102, `boolean`
  `true` and `false`, `uuid` OT-WIRE-405, `date`, `time` and `datetime` OT-WIRE-410 to 413, an enum its integer, a
  `string` its characters), written as UTF-8 with every byte outside the RFC 3986 unreserved set (`A`-`Z`, `a`-`z`,
  `0`-`9`, `-`, `.`, `_`, `~`) as `%` and two uppercase hex digits. A server judges a segment in two steps and answers
  400 `invalid-data` with the reason in `detail`:
  1. the percent-encoding: a lowercase hex digit, an encoded unreserved byte, a raw byte that must be encoded, or a `%`
     without two hex digits is `non-canonical-text`; bytes that are not UTF-8 after decoding are `invalid-utf8`;
  2. the decoded text, judged by the text grammar of its kind in `protocol.md` section 4 exactly as a JSON token of that
     kind is judged, with the same reason: `07` and `+7` for an integer are `syntax` (OT-WIRE-102), `TRUE` for a `boolean`
     is `syntax`, an uppercase `uuid` is `non-canonical-text` (OT-WIRE-405), `2026-02-30` for a `date` is
     `non-canonical-text`, and an integer out of its kind's range is `range`.

  An encoded `/` (`%2F`) is part of a `string` parameter's text, never a path separator. A `string` parameter MUST NOT be
  empty on REST (an empty segment is no route, 404): a client refuses to send one.
- **OT-SES-802.** There are no query, header, cookie or form parameters. A request with a query string is 400
  `query-not-allowed`, or `token-in-url` when the query names `access_token`.

### 10.3 Bodies and media types

| Body | Media type |
| --- | --- |
| one value (a unary request or response, the request of a server stream or of a `file-download`, the `request` part and the response of a `file-upload`) | `application/msgpack` or `application/json` |
| a direction of frames (a client-stream request, a server-stream response) | `application/vnd.opentransport.msgpack-frames` or `application/vnd.opentransport.json-frames` |
| a file (the response of a `file-download`, the request of a `file-upload` of one file and no `request`) | the `contentType` of the file (OT-SES-821, OT-SES-815) |
| the parts of any other `file-upload` request | `multipart/form-data` (OT-SES-816) |
| a problem | `application/problem+msgpack` or `application/problem+json` |

- **OT-SES-810.** A `GET` or `DELETE` request MUST NOT have a body (400 `invalid-data`). A `POST` or `PATCH` request MUST
  have a body whose `Content-Type` is exactly one of the two media types of its row, with no parameter (400
  `unsupported-media-type`); its codec reads the body. A `file-upload` has the form of OT-SES-814 instead.
- **OT-SES-811.** The response media type is chosen by `Accept`: absent or `*/*` means the JSON media type of the
  response's row; exactly one media type of that row means it; anything else is 400 `unsupported-media-type`, answered in
  `application/problem+json`. A problem is answered in the problem media type of the chosen codec. The `Accept` of a
  `file-download` is judged by OT-SES-813 instead. A refusal made before an operation
  is selected (the 404 or 405 of OT-SES-800) is always answered in `application/problem+json`, whatever `Accept` says.
- **OT-SES-813 (`Accept` of a download).** A `file-download` accepts a request whose `Accept` is absent, `*/*`, or a list
  of media ranges of RFC 9110 section 12.5.1 by which at least one media type of the operation is acceptable: the most
  specific range that matches a type decides for it, `q=0` excludes it, and no other weight is read. A request by which
  none is acceptable, or a malformed header, is 400 `unsupported-media-type`. The server may then send any media type
  of the operation. A problem of a `file-download` is `application/problem+json`.
- **OT-SES-814 (the form of a REST upload).** The body of a `file-upload` has exactly one form, and the operation's
  definition in the catalog fixes it: the raw file (OT-SES-815) when the operation has no `request` and its `maxFiles` is
  1 (an absent one is 1, OT-CAT-068), and `multipart/form-data` (OT-SES-816) in every other case. A server that lowers
  `maxFiles` (OT-SES-325) does not change the form. A request in another form is 400 `unsupported-media-type`; no
  header, option or setting selects one. A request with a `Content-Encoding`, whatever its value, is 400
  `unsupported-media-type` (RFC 9110 section 8.4 leaves a coding for the server to refuse), so the bytes that the limits
  count are the bytes of the body. In both forms the server hands the bytes of a file to the handler as they arrive
  and never holds a whole file, in memory or on disk, before it does. (Point P144.)
- **OT-SES-815 (a raw file).** The body is the bytes of the file and nothing else. The header fields of the request stand
  for the `head`, and the end of the body for the `END`:
  - `Content-Type` (RFC 9110 section 8.3) is the `contentType`, exactly one media type of the operation with no parameter;
  - `Content-Length` (RFC 9110 section 8.6) is the `contentLength`, which is null when the request has none (a chunked
    HTTP/1.1 body, or an HTTP/2 or HTTP/3 request without the field). One over `maxFileBytes` is 413 `payload-too-large`,
    `file-too-large` before any byte of the body is read;
  - `Content-Disposition` is absent when the file has no `fileName`; else it is `attachment; filename*=UTF-8''` and the
    name encoded as OT-SES-821 encodes it. RFC 6266 defines the field for a response, and HTTP defines no meaning for it
    in a request: this rule gives it one, in the one form that a download has. A server reads the name as OT-SES-821 says
    and judges `Content-Disposition` in this order (all 400 `invalid-data`): a second field
    (`repeated-content-disposition`), a value in another form (`malformed-content-disposition`), a percent-encoding in a
    non-canonical form such as a lowercase hex digit or an encoded unreserved byte (`non-canonical-text`), bytes that are
    not UTF-8 (`invalid-utf8`), and a name that OT-SES-113 refuses in the order of OT-SES-113 (`file-name-length`, then
    `file-name-character`, then `file-name-reserved`).

  A body of no bytes is an empty file. A body that ends before it is complete (short of its `Content-Length`, or without
  the last chunk, RFC 9112 section 8; a reset stream on HTTP/2 and HTTP/3) is an incomplete request that HTTP itself
  reports: the file fails at the handler and never looks complete.
- **OT-SES-816 (`multipart/form-data`).** The body follows RFC 7578 and the multipart syntax of RFC 2046 section 5.1. Its
  `Content-Type` is `multipart/form-data` with the one parameter `boundary`, whose value is 1 to 70 characters of the
  grammar of RFC 2046 section 5.1.1 (the last one no space), as a token or a quoted string; anything else is 400
  `unsupported-media-type`.
  - **Parts.** When the operation has a `request`, the first part is named `request` and holds that one value, its
    `Content-Type` one of the two media types of a value. A client writes no `filename` on it, and a server ignores one and does not
    judge it as a file name, because browsers write one for a `Blob`; the rules below for the syntax of a header field, and
    the refusal of `filename*`, hold for this part too. Then each file is one part, in order: named `file` when
    `maxFiles` is 1 and `files` when it is more, every file under that same name (RFC 7578 section 4.3). The order is part
    of the form (RFC 7578 section 5.2 forbids an intermediary to change it), so the server reads and validates the
    `request` before the first byte of a file, and holds no file to wait for it. A part with another name is 400
    `invalid-data`, `unknown-part`; a file part before the `request` part is 400 `invalid-data`, `request-not-first`; a
    body without the `request` it needs is 400 `invalid-data`, `missing-request`; and a second `request` part is 400
    `invalid-data`, `repeated-request`.
  - **Header fields of a file part.** They stand for the `head`. `Content-Disposition` is `form-data` with `name` and,
    when the file has a `fileName`, `filename`. Both values are quoted strings, and one without its quotation marks is
    400 `invalid-data`, `unquoted-part-parameter`. The string of `filename` holds the UTF-8 bytes of the name as they are, also those outside ASCII, with `"`
    written as `%22`: the form that browsers write (WHATWG HTML, multipart form data, from-third-party-text), and one that
    RFC 7578 section 4.2 describes. A server reads the bytes between the quotation marks as UTF-8 and `%22` as `"`; bytes
    that are not UTF-8 are 400 `invalid-data`, `invalid-utf8`, and a name that OT-SES-113 refuses is 400 `invalid-data`
    with the code of OT-SES-113 (`file-name-length`, `file-name-character` or `file-name-reserved`). No other escape is written
    or undone, so the first `"` after the opening one ends the string and a `\` stands for itself. `filename*` MUST NOT be
    used (RFC 7578 section 4.2), and a part that has it is refused (400 `invalid-data`, `extended-file-name`). `Content-Type` is the
    `contentType`, and an absent one is `text/plain` (RFC 7578 section 4.4). The `contentLength` is null: RFC 7578 section
    4.8 allows a part no length field, and has a receiver ignore every header field that it does not name.
  - **Header fields of every part.** A part has exactly one `Content-Disposition`, with one `name` and at most one
    `filename`, and at most one `Content-Type` and one `Content-Transfer-Encoding`. A missing `Content-Disposition` is
    `missing-content-disposition`, a missing `name` is `missing-part-name`, a second `Content-Disposition`, `Content-Type`
    or `Content-Transfer-Encoding` (also with an equal value) is `repeated-part-header`, and a second `name` or `filename`
    (also with an equal value) is `repeated-part-parameter`; a server never takes the first or the
    last of two. The names of parameters are compared
    without regard to case (RFC 2045 section 5.1), and a parameter of `Content-Disposition` other than `name`, `filename`
    and `filename*` is ignored (RFC 6266 section 4.4). A `Content-Disposition` whose disposition type is not `form-data`,
    whitespace between a field name and its colon, a field folded over more than one line (as RFC 9112 sections 5.1 and
    5.2 let a server refuse them in a message), or a header field that breaks the syntax in another way, is
    `malformed-part-header`. All of these are 400 `invalid-data`. A client
    writes no `Content-Transfer-Encoding` (RFC 7578 section 4.7). A server ignores one of `7bit`, `8bit` or `binary`, in any
    letter case, which leave the bytes as they are (RFC 2045 section 6.2), and refuses any other value 400
    `unsupported-media-type`; it never decodes a part.
  - **Bytes and end.** The body of a file part is the raw bytes of the file and stands for its `DATA` frames; a part with
    an empty body is an empty file. The end of the body after the close delimiter stands for the `END`. A body whose first
    delimiter is the close delimiter has no part, so it is an upload of zero files: RFC 2046 section 5.1.1 asks for at
    least one part, and this rule makes that one exception. A body that ends without the close delimiter is 400
    `invalid-data`, `missing-close-delimiter`, and one that breaks the syntax of a part in another way is 400
    `invalid-data`, `malformed-part-header`.
  - **Around the parts.** RFC 2046 section 5.1.1 has a receiver ignore what is before the first delimiter (the preamble)
    and after the close delimiter (the epilogue), and accept spaces and tabs at the end of a delimiter line. A server does
    so within the limits below, and a client writes none of the three. Another byte on a delimiter line is 400
    `invalid-data`, `malformed-delimiter`.
  - **Limits.** The body of the `request` part is held to the operation's message limit, as the `MESSAGE` it stands for, and
    the files to the limits of OT-SES-325. The header fields of one part are at most 16, and at most 16,384 bytes without
    their line ends (`part-headers-too-large`); the preamble with its last line end (`preamble-too-large`), and the
    epilogue, counted from after the line end of the close delimiter (`epilogue-too-large`), are at most 16,384 bytes
    each; and what follows the boundary on a delimiter line (the `--` of the close delimiter, spaces and tabs) is at most
    100 bytes without the line end (`delimiter-too-long`). More is 413 `payload-too-large` with that `detail`, and the
    server reads no further to judge it. None of these bytes is progress (OT-SES-329).
    (Point P144.)
- **OT-SES-812.** A frames body is the frames of one direction of section 5.3 without `OPEN`: `MESSAGE` frames, then `END`,
  or a `PROBLEM` in a server's body. Its payloads are in the codec the media type names. A reader refuses it as section 3
  refuses a stream (400 `invalid-data` with the frame reason, for a request); a body that ends without its terminal frame is
  `missing-end`.

### 10.4 Status

- **OT-SES-820.** A success is 200 for every method. A server stream answers 200 when its first frame is ready; a
  failure after that is a `PROBLEM` frame in the body, never a second status. A failure before it is the problem's status
  with a problem body.
- **OT-SES-821 (a downloaded file).** A successful `file-download` answers 200 with the raw bytes of the file as the body,
  and these headers: `Content-Type`, exactly the file's `contentType`; `X-Content-Type-Options: nosniff`;
  `Content-Length`, when `contentLength` is known; and `Content-Disposition`, always: `attachment` or `inline`, as the
  operation's `disposition` says (`attachment` when absent), followed, when the file has a `fileName`, by
  `; filename*=UTF-8''` and the name's UTF-8 bytes with every byte outside the unreserved set of OT-SES-801 as `%` and
  two uppercase hex digits (the form of RFC 8187 section 3.2, which replaces the RFC 5987 that RFC 6266 section 4.3 names). A
  reader turns each `%` and its two digits into the byte and reads the bytes as UTF-8. A name in another form, one with
  another byte encoded or with a lowercase digit, and bytes that are not UTF-8 are refused. A server ignores `Range`,
  never answers 206 and adds no `Content-Encoding`.
- **OT-SES-822 (a download that fails after it started).** A server that cannot complete a file body after the status was
  sent MUST abort the response: HTTP/1.1 closes the connection without the last chunk (or short of `Content-Length`),
  and HTTP/2 and HTTP/3 reset the stream. The body MUST NOT look complete.
- **OT-SES-823 (how long a download may run).** A server aborts (OT-SES-822) an authenticated `file-download` whose
  status 200 has been sent, and whose whole body the transport has not taken (what the transport has taken: OT-SES-824),
  when its token's expiry as OT-SES-224
  gives it (capped at `maximumCredentialLifetime`, from the moment the server accepted the request) plus the server's
  grace of OT-SES-225 has passed, or its token is revoked, as it closes a session, or when its request timeout of
  OT-SES-825 has passed. Before the status, and when its
  status is other than 200, it is ended as OT-SES-824 or OT-SES-825 ends a REST call. A download is authenticated when its request
  carried a token, whatever the operation's `security.roles`: a download of a `roles: null` operation that was called
  with a token is aborted in the same way. An anonymous download is one whose request had no `Authorization` header
  (OT-SES-830). It is aborted in the same way when the expiry that OT-SES-824 gives a call without a token plus the grace has
  passed, and one that the client does not read ends by the no-progress timeout of OT-SES-329.
- **OT-SES-824 (how long a REST call may run).** A REST request is authenticated when it carried a token, whatever the
  operation's `security.roles`. A server judges the token's expiry as OT-SES-224 gives it, from the moment it accepted
  the request, and refuses a token already expired (401 `unauthenticated`). A revocation that the server learns of at any
  moment from the arrival of the request, the validation of its token included (once the validator has returned the
  token's subject; a validation that yields no subject is OT-SES-835), refuses the request or ends the call. The
  server ends the call when that expiry plus the grace of OT-SES-225 has passed, or when it learns that the token was
  revoked: it cancels the handler and uses no result that the handler gives from then on. A request without a token, which only an
  operation whose effective `security.roles` is `null` accepts, has an expiry too: `maximumCredentialLifetime` (one hour by
  default) after the server accepted the request, as an anonymous session has it (OT-SES-226). When that expiry plus the same
  grace has passed, the server ends the call exactly as it ends one whose token expired, whatever its shape: so an anonymous
  call lives no longer on REST than on a WebTransport or a WebSocket session. It has no revocation.
  - If no status has been sent, the answer is 401 `unauthenticated` with `WWW-Authenticate: Bearer` and
    `Cache-Control: no-store`, even if the handler has a result.
  - After the 200 of a server stream, no further `MESSAGE` is sent and the body ends with a `PROBLEM` 401
    `unauthenticated`. A server stream with a frame partly written is aborted as OT-SES-822 does.
  - A response whose status has been sent is let complete when it is a `unary`, `client-stream` or `file-upload`
    response, or a `server-stream` or `file-download` response with a status other than 200. When the transport has not
    taken its whole body before the deadline below passes, the server aborts it as OT-SES-822 does.

  The server writes that 401 or `PROBLEM` after the cancelled handler has returned, and never beside a write of the
  handler. One deadline bounds the end of a call, the server option `terminalWriteDeadline` of OT-SES-944, with the
  default and the bounds that rule gives. It is counted from the decision to end the call, taken at the first of the
  two: when that expiry plus the grace has passed, or when the server learns of the revocation (for an expiry or a
  revocation that falls in the validation of the token, when the validator has returned its result, OT-SES-835). A later
  one does not restart it. It includes the wait for the handler and for the writer. When it passes with the handler still running,
  the server abandons the handler: before the status it answers that 401 then, and aborts the response when the
  transport has not taken the whole 401 within one further `terminalWriteDeadline`; after the status it aborts the
  response. When it passes after the handler has returned and before the transport has taken the whole 401 or `PROBLEM`,
  the server aborts the response. A `file-download` is ended in the same way; after its status 200 that is the abort of
  OT-SES-823. In this rule and in OT-SES-823 the transport has not taken bytes that the server still holds in a buffer
  of its own: on HTTP/2 and HTTP/3 it has taken a response when all of it has been sent within the flow-control credit
  that the client gives, and on HTTP/1.1 when the operating system has accepted all of it for the connection. Bytes
  accepted only into the local QUIC send buffer under the send-buffering setting of OT-SES-945 are still held by the
  server and are not taken for this rule or for OT-SES-823 (or for OT-SES-825 or OT-SES-835). A server
  that cannot tell whether the transport has taken a response that was not complete when it decided to end the call
  MUST treat it as not taken, and abort it when this rule or OT-SES-823 has an untaken response aborted. A response is
  complete when the handler has returned, every write of the body and the completion of the response have returned, and
  none is waiting. Bytes that the transport had accepted before the server decided to end the call may still reach the
  client. A response that was already complete at that moment may still be read by the client afterwards only when the
  server cannot tell that the transport has not taken it, or can no longer withdraw it (for example, an HTTP/2 client
  that opens its flow-control window later). A server that can tell, and can still reset the stream, aborts it as this
  rule and OT-SES-823 say. This does not release the server from aborting a response that was not complete at that
  moment. The server starts to send no result and no `MESSAGE` of the handler after that decision; a response already
  being written follows the bullets above. (Point P137.)
- **OT-SES-825 (a REST request timeout).** A REST request whose configured request timeout has passed is ended as
  OT-SES-824 ends a call whose token expired: the timeout is counted from the moment the server accepted the request,
  the moment it passes is the decision to end the call, and no grace of OT-SES-225 is added. Before the status the answer
  is 503 `unavailable` with `detail` null, `Cache-Control: no-store` and no `WWW-Authenticate` header, whether or not the
  request carried a token (and with `Referrer-Policy: no-referrer` on a `file-download` route, OT-SES-834). A unary result
  that completes after the timeout is answered 503 even when the handler returned one. A server stream whose 200 has
  been sent ends with a `PROBLEM` 503 `unavailable` (`detail` null) in its body, and a `file-download` is ended as
  OT-SES-824 ends one. The 503 is written under the deadline and abort rules of OT-SES-824: the second window is
  `terminalWriteDeadline`. When the timeout passes during the credential validation of OT-SES-835, the timeout wins: the
  server cancels the validator, discards any later result, MUST NOT invoke the handler, and answers 503 `unavailable`
  under `terminalWriteDeadline` (not the 500 of OT-SES-835). Whichever of the request timeout, the credential's expiry
  plus the grace of OT-SES-225, or a revocation triggers first makes the decision to end the call and starts
  `terminalWriteDeadline`; a later one neither changes the answer nor restarts that deadline. The server option
  `requestTimeout` has no default: a configured value MUST be greater than zero and at most 4,294,967,294 ms; the
  infinite value disables the timeout; any other value is refused before serving.
- **OT-SES-826 (which calls a request timeout covers).** A request timeout set for the whole service applies only to a
  `unary` call. It does not apply to a `server-stream`, a `file-download`, a `client-stream` or a `file-upload` call.
  Such a call has a request timeout, and OT-SES-825 applies to it, only when one is set on its operation itself; that
  operation timeout replaces the service-wide one for that operation. A `unary` call has the operation's timeout, or else
  the service-wide one.

### 10.5 Authentication and origin

- **OT-SES-830.** A REST request carries its token in `Authorization: Bearer <token>`. A missing or refused token is 401
  `unauthenticated` with `WWW-Authenticate: Bearer`, except that a missing token is accepted for an operation whose
  `security.roles` is `null` (OT-SES-226, `catalog.md` OT-CAT-120), which needs none; an operation whose effective
  `security.roles` is `[]` still requires a token and answers 401 `unauthenticated` when absent. Only a request with no
  `Authorization` header is anonymous. Any `Authorization` header that is present is judged, on every operation, an
  anonymous one included: the one form that is accepted is a single header field whose value is exactly `Bearer`
  (that spelling), one space and a non-empty token of the characters of a bearer token in RFC 6750 (`b64token`); any
  other value (another scheme, `Bearer` with no token, another letter case of the scheme, an empty value, a list of
  several credentials) and a second `Authorization` header are 401 `unauthenticated`, as is a token the server
  refuses. This form is deliberately stricter than RFC 9110 section 11.1 (scheme names are case-insensitive) and RFC 6750
  section 2.1 (`1*SP` after the scheme): there is one form (design rule 3), so a server built on standard bearer
  middleware has to tighten it. The token is 1 to 8,192 bytes, the bound of OT-SES-111 on every transport: a longer token
  is 401 `unauthenticated`, as a refused one is, and a server's limits on one field line, on the whole header section and
  on the header list of HTTP/2 and HTTP/3 MUST admit an `Authorization` field of `Bearer`, a space and 8,193 bytes, so that a token one byte over the bound is
  judged by this rule (401) and never by the layer (431), and a request whose field passes that admitted size is the 431 of
  that layer, never a 401 of this rule (point P103). A server does not ignore a credential it was given. A server MUST NOT read a cookie as a credential. A cross-origin browser request is allowed only for
  the origins of OT-SES-012 (OT-SES-832).
- **OT-SES-832 (CORS).** A CORS preflight is selected by the value of its single `Access-Control-Request-Method`
  header, compared byte for byte (OT-SES-800). A server MUST answer a preflight that selects
  an operation, from an origin of its allow list (OT-SES-012), with 204, `Access-Control-Allow-Origin` naming that origin (never `*`),
  `Access-Control-Allow-Methods` naming that one method, `Access-Control-Allow-Headers` naming `Authorization`,
  `Content-Type` and `Accept`, `Access-Control-Expose-Headers` naming `Allow` and `WWW-Authenticate` (and, for a route
  of a `file-download`, `Content-Disposition`), and `Vary: Origin`; for a route whose upload is a raw file (OT-SES-815)
  `Access-Control-Allow-Headers` names `Content-Disposition` too; and MUST answer it with 403 and no CORS header when
  the origin is not in the allow list or is absent.
  A preflight that selects no operation (an empty, repeated or unknown method, a method in the wrong letter case, or an
  operation hidden by a path that is not REST) is the 404 or 405 of OT-SES-800, whatever its origin, with no
  `Access-Control-*` header. An actual cross-origin request from an allowed origin carries
  `Access-Control-Allow-Origin` and `Access-Control-Expose-Headers` as above; one from another origin is 403 `forbidden`
  with no `Access-Control-*` header (and any earlier refusal of OT-SES-803 from another origin carries no
  `Access-Control-*` header).
  Every actual response whose content or headers depend on the request's `Origin`, a response to a request without
  `Origin` included, MUST carry `Vary: Origin`, so that a shared cache never serves the response of one origin to another.
  No credential mode involves cookies (`Access-Control-Allow-Credentials` is never sent). A server without an allow list
  serves no cross-origin REST.
- **OT-SES-833.** Every response to an authenticated REST request, a problem included, carries `Cache-Control: no-store`.
- **OT-SES-834.** Every response of a route of a `file-download`, a problem and the answer to an anonymous request
  included, carries `Cache-Control: no-store` and `Referrer-Policy: no-referrer`.
- **OT-SES-835 (a fault in REST credential validation).** A server MUST bound the credential validation of a REST
  request (OT-SES-830) by the server option `credentialValidationDeadline`, with the default and the bounds that
  OT-SES-227 gives. The deadline is counted from the moment the server calls the validator for that
  request. A validator that does not return, or that ignores cancellation, MUST NOT hold the request past the deadline
  (with the same meaning for a runtime that cannot preempt as in OT-SES-227). If the validation returns inside the
  deadline, the server judges the result as OT-SES-830 and OT-SES-824 require (a result at the instant the deadline
  passes may be judged either way). Before the validator returns, the server does not know the token's subject and
  cannot tell whether a by-subject revocation applies to the request. A revocation learned of during validation applies
  once the validator has returned the token's subject within the deadline: the server then refuses the request with the
  401 `unauthenticated` of OT-SES-824 and MUST NOT invoke the handler, aborting that 401 (as OT-SES-822 does) when the
  transport has not taken all of it within one `terminalWriteDeadline` counted from the decision to answer it (what the
  transport has taken is as OT-SES-824 says, and a server that cannot tell treats it as not taken). A token whose
  expiry has passed when the validator returns is refused with the same 401, under the same deadline. When the client
  aborts the request during the validation, the server MUST cancel the validator, discard any later result and MUST NOT
  invoke the handler; it owes no answer. If the deadline passes first, or the validation ends without a result (it
  throws, or it is cancelled for a reason other than OT-SES-825), the validator yields no subject — so the server cannot say that the token is revoked
  (RFC 6750 section 3.1 defines `invalid_token` for a token that is expired, revoked, malformed or invalid for other
  reasons; a server that has no result cannot say that of the token) — and the server MUST cancel
  the validator, discard any later result, MUST NOT invoke the handler, and MUST answer 500 `internal-error` (`detail`
  null, `Cache-Control: no-store` per OT-SES-833, with no exception text on the wire per OT-SES-402), whether or not a
  revocation occurred meanwhile. When the cancellation is that of OT-SES-825, that rule answers 503 `unavailable` instead. The server aborts the 500 (as OT-SES-822 does) when the transport has not taken all of
  it within one `terminalWriteDeadline`, counted from the decision to answer it. What the transport has taken is as
  OT-SES-824 says, and a server that cannot tell treats it as not taken. A refused token stays 401 `unauthenticated`
  (OT-SES-830); a validator SHOULD return a refusal, not throw, for a token it cannot read. (Point P137.)
- **OT-SES-831.** A REST call runs the same resolution (section 5.2), roles, validation and handler as the session call,
  and answers the same problems (OT-SES-411).

### 10.6 Hubs on REST

- **OT-SES-840.** Each REST request to a hub operation has its own hub instance; nothing a request leaves in a hub is seen
  by another request. A `push` is never sent on REST.

### 10.7 What an OpenAPI emitter needs (informative)

The emitter (another package) writes, for each operation that lists `rest`: the path with its parameters (`in: path`,
the schema of the kind, `required: true`), the method, the request and response bodies under the media types of 10.3
(a `file-download` answers under each media type of its `file` with a raw binary body; a `file-upload` is below),
the frames media types of a stream with the item schema in an `x-opentransport-frames` extension, every status of
`problems` plus 400, 401, 403, 404, 413, 429, 500 and 503 with the `Problem` schema, the bearer security scheme projected
from the operation's effective `security.roles` (`catalog.md` section 8.2) — `roles: null` emits `security: []` with no
`x-roles`; non-empty `roles: ["..."]` emits `security: [{"bearer": []}]` with `x-roles: ["..."]`; and empty `roles: []`
(deny-all, including omitted `service.security` of `1.0`) emits `security: [{"bearer": []}]` with `x-roles: []` (do not confuse
catalog `roles: []`, which denies all callers, with OpenAPI `security: []`, which allows anonymous calls) — and for a
duplex or a `push` operation (not projected) an `x-opentransport` extension naming the session key, so that a reader of
the document sees every operation of those two shapes. An operation of a hub that is a `unary`, a `server-stream`, a
`client-stream`, a `file-download` or a `file-upload` and lists the session pair only (`catalog.md` OT-CAT-061) is not
written to the document at all: it is not exposed as REST, and the document describes the REST surface; a duplex or a
push keeps its `x-opentransport` entry (above).

A `file-upload` has the one request body of its form (OT-SES-814), `required: true`, with the operation's `file` in an
`x-opentransport-file-upload` extension of the operation:

- A raw file: `content` has one entry for each media type of the `file`, each an empty Media Type Object (OpenAPI 3.2,
  Considerations for File Uploads: binary content may omit the `schema`), and an optional header parameter
  `Content-Disposition` of type `string` carries the name.
- Parts: `content` has the one entry `multipart/form-data`. Its `schema` is an object with the property `request`, when
  the operation has one, and then `file` with the empty schema or `files`, an array of the empty schema with `minItems`
  and `maxItems`; all of them are `required`. Its `encoding` gives `request` the `contentType`
  `application/json, application/msgpack` and the file property the media types of the `file`, joined by `", "`. The
  description of the body says that `request` is the first part, because named properties state no order.

```json
{ "required": true, "description": "The part request comes first.", "content": { "multipart/form-data": {
  "schema": { "type": "object", "required": ["request", "files"], "properties": {
    "request": { "$ref": "#/components/schemas/Contracts.Files.AttachmentNote" },
    "files": { "type": "array", "minItems": 1, "maxItems": 4, "items": {} } } },
  "encoding": { "request": { "contentType": "application/json, application/msgpack" },
    "files": { "contentType": "application/pdf, image/png" } } } } }
```

The schema of a kind in that document admits a superset of the text of the kind: it carries the pattern and the
bounds that a schema can state, and `x-opentransport-kind` names the kind whose text rules are `number-text.md` and
`protocol.md` section 4. A request that the schema admits and the kind refuses (`1.0` for an `int32`, `-0`, a datetime with
an offset of `+00:00` or `-00:00`, a date or a time out of range, a decimal in a non-canonical exponent form, a datetime
out of range) is refused as any value is, 400 `invalid-data` for a body and a parameter. There is one
text, so a client sends the canonical text and the document does not widen it, and no member such as
`x-opentransport-text` is added, because it would state the same text a second time (point P111). A decimal (`decimal32`, `decimal64`, `decimal128`) in
the document is a JSON number and never a quoted text.

## 11. WebSocket binding

### 11.1 Messages

- **OT-SES-900.** The upgrade follows section 2 (`<mount>-ws`, the protocol token in `Sec-WebSocket-Protocol`, `Origin`,
  no credential carrier). Every message MUST be a binary message holding a stream id (a QUIC varint in its shortest form)
  and exactly one frame of section 3. A peer MUST close the session (`protocol-violation`) on a text message, a stream id
  that is not shortest (`non-shortest`), a message that ends inside the id or the frame (`under-read`), and bytes after
  the frame (`frame-length`).
- **OT-SES-901.** The stream id 0 is the control stream. The client opens an operation stream by sending its `OPEN` with
  the next id: 1 for the first, then exactly one more than the previous. A server MUST close the session
  (`protocol-violation`) on a new id that skips a number or is not carried by an `OPEN` (`unknown-stream`).

### 11.2 Ending

- **OT-SES-910.** A direction ends with its terminal frame (there is no FIN). A stream whose two directions ended is over,
  and its id is never used again. A frame for an id that is over, or that was never opened, MUST close the session
  (`protocol-violation`, `unknown-stream`), except a `RESET` for an id that is over (OT-SES-922). A frame other than a
  `RESET` that follows the terminal frame of its own direction on a stream that is not over (a `MESSAGE` after the `END` of the same sender, the other direction still
  open) is `frame-order` (OT-SES-105) and the receiver resets the stream with `frame-error` (OT-SES-340, OT-SES-342),
  never `overloaded`, which is the code of a buffer cap.

### 11.3 Reset

- **OT-SES-920.** `RESET` (type `20`, a one-byte payload, the code of section 7.1) ends both directions of its stream.
  A side that receives a `RESET` for a stream whose own direction has not ended MUST answer it with a `RESET` of the same
  id (with `cancel`) and send nothing more on it. A direction has ended once its terminal frame has started to be
  written (OT-SES-943): a terminal frame that is still queued when a `RESET` is read is discarded with the other
  frames of that stream that have not started, and the side answers. A side that sent a `RESET` MUST discard the frames of that id that
  arrive until it reads the answer, or the peer's terminal frame of the direction it reset, and then forgets the id (OT-SES-923
  says which `RESET` frames wait for an answer, and bounds them).
- **OT-SES-921.** A `RESET` with a code the table does not hold is read as `internal-error` (OT-SES-500).
- **OT-SES-922.** A `RESET` is answered at most once, and an answer is never answered: the `RESET` that a side reads
  after it sent its own is the answer (two `RESET` that cross are the answer of each other), and no side sends a third.
  A `RESET` for an id that this side holds no stream for, because the stream is over (OT-SES-910) or was already reset
  and answered, is dropped: it is not answered, it changes no code that the stream recorded, it raises no reset a
  second time, and the session goes on (this is the exception of OT-SES-910 for an id that is over, not a second
  reading of `unknown-stream`). A `RESET` for an id that was never opened, an id greater than the last id that the client opened, closes the session on either side (`protocol-violation`, `unknown-stream`, OT-SES-901 and OT-SES-910):
  a side tells the two apart with the one number it keeps for OT-SES-901, and no table of ids. A conforming peer can lose one race that sends it, a cancel that crosses the end
  of the call, so a side that closed the session for it would let a caller end a session by cancelling, and a side that
  answered it would have two sides answering each other's answers for ever (point P126).
- **OT-SES-923 (ids that wait for an answer).** On the WebSocket a side that sends a `RESET` for an operation stream
  whose peer direction has not ended, and that is not itself the answer to a `RESET` (OT-SES-922), holds the id of that
  stream until it reads the answer or the peer's terminal frame (OT-SES-920); a `RESET` that answers, and one sent
  after the side read the peer's terminal frame, waits for nothing and holds no id. The side MUST release the stream
  and every buffer of the stream when it decides to send the `RESET` and keep the number alone (these ids are a
  separate, bounded set, not the table of ids that OT-SES-922 rules out for telling an id that is over from one that
  was never opened). It MUST NOT hold more than 1,024 such ids at once, for a server and for a client alike; the number
  is fixed and is no option. A side that would send a `RESET` that makes the 1,025th closes the session
  (`overloaded`) instead and sends none. A conforming peer answers a `RESET` as it reads it, so the ids held are the
  resets that were sent within the time the peer takes to answer, a round trip plus the wait of at most one frame
  being written. That frame can wait up to 60 s while the peer has paused (OT-SES-931, OT-SES-943); the number stays the
  same,
  so a side that decides more than 1,024 such resets during one wait closes its session `overloaded`. A client that is refused, or that cancels, more than 1,024 streams within that time is closed
  `overloaded` as a peer that never answers is; on a link of 300 ms that is over 3,400 streams a second. 1,024 held
  numbers are a few kilobytes. (Point P129.)

### 11.4 Buffers

- **OT-SES-930.** The WebSocket has no per-stream flow control. A side MUST cap what it holds in these four places, and
  refuses at each as stated: per stream (the message limit of the operation): it resets the stream with `overloaded`,
  except the stream of a `file-upload` or a `file-download`, for which it pauses reading (OT-SES-931); on
  the control stream (the payload of the frames it has read and not yet started to judge: 16 KiB, the payload limit of
  one control frame, so one frame being judged and one waiting fit): it closes the session (`overloaded`); per session
  (the per-session byte budget, the option `sessionBufferBytes`, 16 MiB by default, which a server may lower and never
  raise): it closes the session (`overloaded`); and among the streams it has accepted (an `OPEN` read off the connection
  and not yet resolved or refused by the protocol layer, OT-SES-951; a `RESET` of the peer removes its stream from the
  queue at once): at most the operation cap plus two, the allowance of OT-SES-951, and a peer that opens more while the
  receiver has not judged those closes the session (`overloaded`). A stream in that queue does not yet count toward the
  operation cap of OT-SES-951: the protocol layer makes that check when it resolves the `OPEN`. Every frame a side holds,
  received or to send, is charged to the per-session byte budget at its payload length plus 64 bytes, the object that
  holds it, from its first byte read (or its enqueue) until it is decoded and handed to the application, refused, dropped
  (OT-SES-920, OT-SES-922), or
  fully written, so that a peer that sends many frames of one byte is bounded in objects as well as in payload bytes. What
  a server holds for a `MESSAGE` or an `OPEN` is charged at the payload plus 64 bytes for each value in it, from the
  moment the frame has been read and in place of the frame's own charge (OT-SES-353). A side MAY hold back its own producers
  instead of queuing what they write. The term "session cap" is the number of sessions (`maxSessions`, OT-SES-005) and
  never this budget. (Points P99 and P104.)
- **OT-SES-931 (a full file stream pauses the connection).** RFC 6455 defines no flow control: a receiver slows its peer
  only by not reading, which fills the TCP receive window. A receiver, a server for a `file-upload` and a client for a
  `file-download`, that has read the stream id and the frame header of a `MESSAGE` or a `DATA` whose payload would take what it holds
  of that stream over the per-stream cap of OT-SES-930 MUST NOT reset the stream for it. It reads as much of
  that payload as there is room for and then stops reading the connection. Each time the application takes some of what is
  held, it MUST read on as far as the new room goes, and MUST NOT wait until the rest of the payload fits: a peer cannot
  tell a side that reads nothing meanwhile from one that has stopped. The pause begins at the first stop and ends when
  the whole payload has been read, or when the stream has ended or was reset. A frame over the message limit is still refused from
  its header (OT-SES-101), so a frame that waits always fits an empty buffer.
  - **What waits.** Every other stream of that WebSocket and the control stream wait with it: a `RESET`, a `REFRESH`, a
    `DRAIN`, a ping and a close that arrive during the pause are read, answered and judged when it ends. The side goes on
    writing.
  - **The other caps stay.** The per-session byte budget, the cap of the control stream and the cap of accepted streams
    close the session as OT-SES-930 says. A stream that carries no file is reset at the per-stream cap as before.
  - **The silence timer.** The time of the pause in which there is no room counts neither toward the `idleTimeout` in
    which the paused side has received nothing nor toward the rate of the message it has begun to read (OT-SES-940). So
    that the peer's own `idleTimeout` does not pass, a paused server goes on sending its pings, and a paused client,
    which reads no ping and so answers none, MUST send a ping or an unsolicited pong (RFC 6455 section 5.5.3) at least
    every `keepAliveInterval` of the pause (10 s by default, and never more).
  - **The other deadlines run.** A credential's expiry plus the grace closes the session (OT-SES-225) even when a
    `REFRESH` waits unread. The pings and pongs of a paused client do not excuse a frame that it does not take: a server
    whose frame on the wire has had no part taken for 60 s aborts the connection (OT-SES-943), so a pause in which the
    client reads nothing for longer than that costs the client the connection and not the one transfer. A shorter pause
    can cost another call: a small frame of it that is on the wire, with no time in hand, is due after
    `minimumResponseRateAfter`, 5 s by default, so the server resets that stream when the pause makes the frame late
    (OT-SES-947). The transfer that caused the pause ends when the timeout of OT-SES-329 passes on either side; each side counts its own progress.
  - **A close ends the pause.** When the side starts to close the session, for any reason, the pause ends: the side reads
    on, and drops what it reads without judging it, except the peer's close frame, until the close has completed or the
    2 s of OT-SES-942 have passed. Bytes left unread could turn the end of the TCP connection into a reset that destroys
    the close frame on its way (RFC 6455 section 7.1.1 has an endpoint discard the trailing bytes it received).
  - **A receiver that cannot pause.** The `WebSocket` interface of a browser delivers every message and has no means to
    stop reading. A side on it cannot follow this rule, and resets the stream `overloaded` at the per-stream cap.

  (Point P143.)
- **OT-SES-932 (a sender that sees only a count).** A transport that sends from a queue of its own and reports only how
  many bytes are still queued (the `bufferedAmount` of a browser `WebSocket`) has taken a write when the frame is handed
  to it. On such a transport the count is part of the per-session byte budget (OT-SES-930): the budget is one total of
  the count and the charges of the frames that the side holds, received or waiting to be handed over. A frame counts
  here with the bytes of its whole WebSocket message, the stream id, the frame header and the payload, which is what it
  adds to the count, and it no longer has its charge of payload plus 64 bytes once it is handed over.
  - **Wait.** The lower mark is half of the budget (8 MiB at the default). While the count is not 0 and the count plus
    the next frame is over the mark, the side MUST wait: it hands over neither that frame nor one behind it. The
    interface reports no event for a count that falls, so the side reads it again, at an interval that is the
    implementation's. The wait has no time limit of its own; OT-SES-329 ends a file transfer that makes no progress.
  - **Source of a file.** While a frame of a file waits, of a `file-upload` or of a `file-download`, the side takes no
    bytes from the source of the files of that stream.
  - **Close.** A frame that waits is held and has not started: it is charged as OT-SES-930 says, and is discarded when its
    stream is reset (OT-SES-920). The `OPEN` of a call waits so, and is not held back from the queue. When the total
    passes the budget, the side MUST close the session `overloaded` as OT-SES-930 says, and that close does not wait.

  On such a transport the aborts of OT-SES-943, the minimum rate of OT-SES-947, the 2 s close-frame bound of OT-SES-942,
  and the
  WebSocket control-frame priority of OT-SES-945 do not apply: the side hands over nothing more after that close, reports
  `overloaded` at once, and the queued bytes stay until the browser ends the connection. (Points P142 and P143.)

### 11.5 Ping and close

- **OT-SES-940.** The server sends a WebSocket ping at least every `keepAliveInterval`, the option of OT-SES-021 with
  the same default of 10 s, the same bounds and the same refusal before serving. A side of a WebSocket cannot see the
  idle timeout of its peer, so the interval in use here is 10 s at most, whatever higher value is configured, as
  OT-SES-021 says of a QUIC stack that does not expose it. Both sides answer pings with pongs (RFC 6455). A ping and a
  pong are RFC 6455 control frames, not session frames. A control-frame payload is at most 125 bytes (RFC 6455); a
  keep-alive ping carries no payload. That payload maximum is the frame size limit of this section. This protocol adds
  no ping-storm limit. A side MUST hold at most one pong that it has not started to write, the answer to the latest
  ping, which RFC 6455 section 5.5.3 allows. A pong that waits behind a frame on the wire MUST NOT stop the side from
  reading: a side that stopped would miss the next pings and take a live peer for a silent one (OT-SES-943). None of
  this counts as a `REFRESH` frame or as activity for any session deadline (OT-SES-250 to OT-SES-256, and the deadlines
  of section 12).
  - **Silence.** A side that has received nothing for its `idleTimeout`, the option of OT-SES-021 with the same default
    of 30 s and the same bounds, closes the connection. Any byte received counts, those of a message that is not whole
    yet included, as any packet does for the idle timeout of QUIC: a large message on a slow link leaves no room for a
    pong. The time in which the side itself has paused reading is not counted (OT-SES-931).
  - **A message that is not whole.** It holds up everything behind it, so a side MUST judge it whatever the state of its
    stream. On an open stream OT-SES-510 judges it (with `minimumUploadRate` and `minimumUploadRateAfter` at the server,
    and with `minimumResponseRate`, `minimumResponseRateAfter` and the no-progress deadline of OT-SES-510 at the
    client), and OT-SES-336 the frames of a `file-upload`. On a stream that the side has reset, for any reason
    (including a reset under OT-SES-336 for the whole upload or under OT-SES-510 for a single request), or that is over,
    the side drops the bytes and still judges the unfinished message by its own bytes from its first byte, with the
    values of the transport (OT-SES-952). The `idleTimeout` starts only when that message itself is found below the rate
    (or, at the client, without a completed 14,400-byte part for its no-progress deadline, OT-SES-510), or, for an
    `OPEN`, after its 10 s had passed; a
    reset under OT-SES-336 or the single-request rule does not start it while that message itself keeps the rate. When
    the stream was open until the message itself was found below the rate or without progress, that `idleTimeout` starts
    at its reset. When the message is still not whole one `idleTimeout` later, the side closes the connection by this
    rule, whatever pings and pongs came meanwhile. A message that keeps the rate has no limit. The side closes in the
    same way when a message has not brought a whole stream id one `idleTimeout` after its first byte. The interface of a
    browser delivers only whole messages, so a side on it judges none.
  - **What defers the close.** What the side itself writes is nothing received: no frame, ping or pong of its own starts
    this time again. One thing defers the close: while a data frame of the side is outstanding whose write started, or
    of which the transport took a part, less than one `idleTimeout` ago, the side does not close for silence, because
    the peer may be reading and may not have reached a ping behind the frame. When the transport has taken such a frame
    whole, the `idleTimeout` starts afresh at that moment. A frame counts here only when it made the side wait: it was
    outstanding for at least 1 s of the session clock, from the start of its write (point P143). A frame outstanding
    for less than 1 s when the limit passes does not defer the close. A frame taken sooner defers nothing and starts
    nothing afresh, whether its write completed at once or asynchronously, so a peer that has vanished is found although
    small frames are still accepted for it.
  - **The close.** The WebSocket close frame of that close carries no status code and no reason. The end is not a
    session close of OT-SES-240: there is no code to send. Each side reports the session as `going-away` (OT-SES-242).
    An implementation MUST NOT invent a close code for it, and MUST NOT read the local indication that no status arrived
    (RFC 6455 code 1005, which is never on the wire) as a code the table of section 4.7 does not hold.
- **OT-SES-941.** A session close uses the WebSocket close code of section 4.7 and the code's name as the reason. A
  transport close that carries no status code (OT-SES-940) is not a session close.
- **OT-SES-942 (a close does not wait for a write).** A side that receives a WebSocket close, or decides to close, sends
  its close frame, the one it starts or the one that answers, after the frame it is writing and after no other: it
  abandons every frame it has not started and owes nothing for them (OT-SES-241), and a frame that is partly written is
  never followed by other bytes. If the close frame has not gone 2 s after the moment the side received the close or
  decided to close, the side closes the connection without one. Neither is a new session close: the code the side already
  has stands (OT-SES-240). The 2 s are counted on the session clock. (Point P105.)
- **OT-SES-943 (a frame the peer does not take).** On the WebSocket a frame that has started stays on the wire until it
  is taken, and everything else waits behind it, a `RESET` and a close frame included. So the frame on the wire is
  judged whichever stream it belongs to, and its end is the end of the connection. The side then aborts the transport.
  It sends no close frame, because none can pass behind the frame, and it reports the session closed `overloaded`; the
  peer may never see that code. Each time is counted from the start of the write and again from each part of the frame
  that the transport takes, except the fixed bounds named below (OT-SES-945's 30 s, OT-SES-221's 5 s).
  - **A server: 60 s, whatever pings come.** A server MUST abort the transport when it has written a frame of which no
    part has been taken for the time that the frame has: `fileNoProgressTimeout` for a frame of a `file-download`
    (OT-SES-329), `messageWriteDeadline` for every other one (OT-SES-946), 60 s each by default. The value is that of
    the operation for a frame of its call, and for any other frame that of the transport (OT-SES-952). A
    post-authentication frame of the control stream has the fixed 30 s of OT-SES-945 instead, counted once for the whole
    frame: a part taken does not start them again. A refusing `PROBLEM` 401 of OT-SES-221 after a taken answering
    `HELLO` has the fixed 5 s of that rule instead. The server's answering `HELLO` is OT-SES-222, and a client's
    `HELLO` or `AUTHENTICATE` is OT-SES-228. A ping or a pong shows that the peer lives and not that it reads,
    and excuses nothing. A `REFRESH` moves none of this.
  - **A server: a frame below the minimum rate.** When a part is taken below the rate of OT-SES-947, the server resets
    the stream, and the `RESET` follows the frame. When a further part of that same frame is taken below the rate, the
    server MUST abort the transport.
  - **Either side: a silent peer.** A side MUST abort the transport when no part of the frame has been taken for its
    `idleTimeout` (30 s by default) and one of these holds as well: it has received no ping and no pong for its
    `idleTimeout`, or a limit of OT-SES-940 has passed. A whole message is not a ping: a peer that sends messages, sends
    no ping or pong and takes nothing is aborted so. The time in which the side itself has paused reading, and so reads
    no ping, does not count. A connection that TCP reports as ended or reset ends at once.
  - **How a part taken is seen.** A write tells its caller only that all of it was taken. A side MUST therefore give the
    transport a frame in the parts of OT-SES-947 and wait for each before it writes the next: as several writes of the
    bytes of one WebSocket frame to the stream below it, or as fragments of the message (RFC 6455 section 5.4). A part
    is taken when its write completes. What the side sees is what the operating system accepts, not what the peer's
    application reads. TCP lets a receiver keep the window shut until much of its buffer is free (RFC 9293 section
    3.8.6.2.2), so a peer that reads very slowly can look, for longer than these limits, like one that reads nothing.
  - **The limit of this.** A peer that reads too slowly to show a part taken within a limit is treated as one that reads
    nothing, and loses the transfer, the stream or the connection as the rule in question says. Nothing in the protocol
    tells the two apart. As a measurement, not a guarantee (Linux, loopback, segments of 1,460 bytes, a receive
    buffer sized by the kernel): a peer that read 5,000 bytes a second showed no part taken in the 45 s of the
    measurement, and one that read 50,000 bytes a second showed one at least every 5.5 s. A host that expects slow clients
    raises `fileNoProgressTimeout` (OT-SES-329), and `messageWriteDeadline` (OT-SES-946) for its other operations. That
    alone does not help a peer with no time in hand: a full part is late after 60 s at the default rate (OT-SES-947), so
    the host lowers `minimumResponseRate` with it, and raises `minimumResponseRateAfter` for small frames; a client on
    such a link must lower its own `minimumResponseRate` and raise its own `minimumResponseRateAfter` (and
    `messageWriteDeadline` or `fileNoProgressTimeout`) too, or the client will end the call itself (OT-SES-510). (Points
    P143 and P146.)
  - **Frames with a fixed 30 s.** A side MUST abort the transport in the same way when `AUTHENTICATED`, or the
    `PROBLEM` 403 `subject-changed` of OT-SES-254, has not been taken 30 s after the side decided to write it, the time
    it waits behind another frame included and whatever part of it was taken. Other post-authentication control-stream
    frames of OT-SES-945 (`REFRESH`, `REFRESHED`, `DRAIN`, and a post-readiness control `PROBLEM` other than that 403)
    keep the fixed 30 s of OT-SES-945 counted from when writing that frame to the transport starts, not from the
    decision to write it and not including time spent waiting behind another frame. The server's answering `HELLO` of
    OT-SES-211, including the `HELLO` that must go before a `version-mismatch` close, is not this fixed 30 s: the
    handshake deadline of OT-SES-222 closes `handshake-timeout` at 10 s after the session was established, and
    OT-SES-942 then bounds the close frame when the held `HELLO` keeps it from going. A client's `HELLO` and
    `AUTHENTICATE` are not this fixed 30 s either: OT-SES-228's `handshakeTimeout` bounds them. A refusing `PROBLEM` 401
    of OT-SES-221 after a taken answering `HELLO` has the fixed 5 s of that rule instead (abort and report `overloaded`,
    whatever pings come).
  - **A refusing `PROBLEM` 401 with a fixed 5 s.** After the answering `HELLO` was taken, a server MUST abort the
    transport in the same way when the refusing `PROBLEM` 401 of OT-SES-221 has not been taken 5 s after writing that
    frame to the transport started, whatever part of it was taken, whatever pings the peer sends, and report the session
    closed `overloaded`.
  - **A close that the side decides** ends the session although the frame waits: the close frame cannot pass, so the
    connection ends without one 2 s later (OT-SES-942). A server closes at the expiry of the credential plus the grace
    (OT-SES-225), at a revocation and at a full budget (OT-SES-930), among others.
  - **A client has no 60 s here,** as it has none on WebTransport: its operation frame may wait while a server that
    sends pings has paused (OT-SES-931). It waits until the server closes, a transfer it has paused for ends
    (OT-SES-329), or its application closes the session.

  A stream cancel never abandons a frame that is on the wire: the frame whose write has started is written whole, the
  frames of that stream that have not started are discarded, and the stream alone ends, with its `RESET` after that
  frame (OT-SES-920), while the session goes on. The limit of OT-SES-940 on a message that is not whole, when it passes
  while a frame is outstanding, ends the connection when the write has been taken (a close frame without a code), or by
  this rule, whichever comes first. Its limit on silence is deferred while the frame is outstanding, as OT-SES-940
  states, and starts afresh when the frame has been taken whole. The times are counted on the session clock. This rule is the WebSocket's: a
  WebTransport stream is reset alone (OT-SES-500), except the control stream, whose untaken post-authentication write
  closes the session under OT-SES-945 (the answering `HELLO` under OT-SES-222; a refusing `PROBLEM` 401 under
  OT-SES-221). (Points P105 and P146.)
- **OT-SES-944 (a terminal frame the session writes itself).** A server MUST bound every terminal frame that it writes
  itself on an operation stream, a `PROBLEM` or an `END` that no handler of the application wrote (the refusal of a record
  open, the `PROBLEM` 500 `internal-error` after a handler or a hub that failed, the `END` after a deleted record of OT-SES-704,
  the `END` or the `PROBLEM` of OT-SES-334, the `PROBLEM` 503 `client-too-slow` of OT-SES-613, counted from the moment the queue
  reached its limit), and the terminal frame that a handler writes, by one deadline, the
  server option `terminalWriteDeadline`, counted from the moment the server decides to write the frame (for a handler, from
  its call to write it), or from the moment the transport has taken the last `MESSAGE` or `DATA` before it on that stream, whichever is
  later, and including the wait for the writer of the stream. Until that frame is taken, its own deadline runs alone
  (OT-SES-946, for a `file-download` OT-SES-329), so that an answer whose `END` follows at once is not cut off after
  five seconds. When the option is unset the deadline MUST be
  five seconds. An implementation MAY allow the option to be configured. A configured value MUST be greater than zero and at
  most 30 seconds, the ceiling of the other waits of the session (section 12), and a server MUST refuse any other value
  before it serves a session. When the deadline passes before the transport has taken the whole frame (on WebTransport, within the flow-control credit the peer gives the stream, as OT-SES-613 states for a
  channel, and as the send-buffering definition of OT-SES-945 changes it for this rule), the server MUST reset the stream with `internal-error`, write no further frame on it (OT-SES-501) and release its operation slot (OT-SES-951) at the reset:
  a peer that never reads a stream MUST NOT keep the slot of that stream through a terminal frame, stall the control loop or stall the teardown of
  the session. The `PROBLEM` of a re-judge is bounded by OT-SES-259 and not by this rule. On the WebSocket a frame whose
  write has started is on the wire and is finished (OT-SES-943), and every frame of the stream that has not started is
  discarded, the `RESET` being the next frame of that stream: the deadline bounds the wait for the writer and the start of
  the write. A session that is already closing owes neither this reset nor the frame (OT-SES-241). This rule covers
  operation streams only. A post-authentication write on the control stream is bounded by OT-SES-945 (no option, close
  `overloaded`, the same fixed 30 s on the WebSocket). The server's answering `HELLO` is OT-SES-222; a refusing
  `PROBLEM` 401 after a taken answering `HELLO` is the fixed 5 s of OT-SES-221; a client's `HELLO` and `AUTHENTICATE`
  are OT-SES-228. (Point P116.)
- **OT-SES-945 (a control-stream write the peer does not take).** Both sides (server and client) MUST bound every
  post-authentication frame written on the control stream (`AUTHENTICATED`, `REFRESH`, `REFRESHED`, a control `PROBLEM`
  after the session is ready, including the `PROBLEM` 403 `subject-changed` of OT-SES-254, and `DRAIN`) by 30 s, fixed
  with no option, counted for each frame on the session clock from when writing that frame to the transport starts
  (until the transport has taken the whole frame). The server's answering `HELLO` of OT-SES-211 is not this rule:
  OT-SES-222's handshake deadline bounds it (and a refused `AUTHENTICATE` that waits for that write). A client's
  `HELLO` and `AUTHENTICATE` are not this rule: OT-SES-228 bounds them. A refusing `PROBLEM` 401 of OT-SES-221 that
  follows a taken answering `HELLO` is not this rule: the fixed 5 s of OT-SES-221 bounds it. The transport has taken the
  frame when all of its bytes have been sent within the flow-control credit the peer gives (as OT-SES-824 states for a
  REST response): on WebTransport, the stream and connection credit of OT-SES-351, except as send buffering changes it.
  - **Send buffering (QUIC).** An implementation whose QUIC stack lets send buffering be turned on or off MUST offer
    it as both a default setting and a per-endpoint override, on by default, except for a file stream (next bullet). With send buffering on, the transport has
    taken a write when the local QUIC stack has accepted all of its bytes into its send buffer: a bound, still counted
    from where its rule starts it, passes only when that buffer cannot accept the remaining bytes in time, and a peer
    that withholds credit is not noticed before then. With send buffering off, the transport has taken a write when the
    peer has acknowledged in QUIC all of its bytes. A QUIC stack that offers no such setting is as with send buffering
    on when it buffers. Wherever another rule of this specification says that a write over HTTP/3 or WebTransport is
    taken, or sent within the peer's flow-control credit (OT-SES-221, OT-SES-222, OT-SES-329, OT-SES-613, OT-SES-944, OT-SES-946, OT-SES-947),
    this definition applies on a stack
    that buffers or has the setting. It does not apply to OT-SES-823, OT-SES-824, OT-SES-825 or OT-SES-835: those rules keep their
    own meaning of taken (bytes the server still holds in a buffer of its own are not taken, including bytes only in
    the local send buffer; P137 point 8), whatever this setting. It does not apply to the 2 s close-capsule bound of
    OT-SES-240: that bound is always peer acknowledgement of the capsule and the peer's end of its CONNECT direction,
    whatever this setting (a capsule only in the local send buffer has not satisfied it).
  - **Send buffering of a file stream.** On WebTransport, send buffering is off by default for the operation stream of a
    `file-upload` or a `file-download`, at the client and at the server, so that a file does not fill the send buffer.
    Only the per-endpoint override of that operation turns it on; the default setting does not, and it goes on governing
    every other stream. The meaning of taken above holds for each stream by itself, also on a QUIC stack whose own
    setting covers a whole connection.
  - On WebTransport, the session close travels outside stream 0. When the 30 s pass before the transport has taken the
    whole frame, the side MUST close the session `overloaded` (code 7, ASCII reason `overloaded`, OT-SES-240), abandon
    the control-stream write only by the `WT_SESSION_GONE` reset that ends the session's streams (never with an
    application reset code), and report the session closed `overloaded`, delivering nothing further (OT-SES-266). The
    2 s bound of OT-SES-240 applies to sending the close capsule and ending the peer's CONNECT direction as that rule
    states.
  - On the WebSocket, a control-stream frame is the next frame written after the frame currently on the wire, ahead of
    queued operation data. Once its write to the transport starts it has the same fixed 30 s, whatever pings the peer
    sends. When they pass the side aborts the transport as OT-SES-943 says, with no close frame, and the session is
    reported closed `overloaded`.
  - On the WebSocket, a `REFRESH`, a `REFRESHED`, a `DRAIN` or a post-readiness control `PROBLEM` that waits behind the
    frame on the wire has no time limit of its own: it waits as long as that frame does, which OT-SES-943 bounds. The
    drain deadline of a server runs on and closes `going-away` (OT-SES-230). The `PROBLEM` 403 `subject-changed` alone
    keeps its flat 30 s from the decision to write it under this rule (and under OT-SES-943).

  On a client `REFRESH`, the pending `refreshAuthentication()` or automatic refresh fails with the report of the closed
  session (`overloaded`): an automatic refresh reports `authenticationRefreshFailed` once with that closed session and
  no local problem (`connection-lost` of OT-SES-412 is only for a lost connection, OT-SES-264), as a
  `refreshAuthentication()` waiting for its answer fails with the report of the closed session under OT-SES-264 for
  `going-away`, and no further refresh is attempted on the closed session. After an accepted `REFRESH`, the re-judge of
  OT-SES-253 starts when the credential is replaced and MUST NOT wait for `REFRESHED` to be taken. This rule is distinct
  from OT-SES-264 (a control-stream write that fails ends the session as `going-away`), from OT-SES-944
  (`terminalWriteDeadline` bounds operation streams only, because the control stream is never reset alone, OT-SES-202),
  from OT-SES-222 (`handshake-timeout` is for a `HELLO` or `AUTHENTICATE` that has not arrived at the transport, and for
  the server's answering `HELLO` that the transport has not taken within the handshake deadline; answering `HELLO` under
  OT-SES-211 is handing it to the transport for sending, as OT-SES-223 defines for `AUTHENTICATED`), from OT-SES-228
  (a client's `HELLO` and `AUTHENTICATE`), and from OT-SES-221 (a refusing `PROBLEM` 401 after a taken answering `HELLO`
  closes `overloaded` at 5 s). It does not change when a server becomes ready (OT-SES-223). When a post-readiness
  control `PROBLEM` (OT-SES-254) cannot be taken within 30 s, the session closes `overloaded` rather than waiting
  indefinitely: by this rule on WebTransport, by the flat 30 s of OT-SES-943 on the WebSocket. An untaken
  `AUTHENTICATED` is `overloaded` at 30 s under this rule. The QUIC idle timeout (OT-SES-021), the WebSocket silence
  timer (OT-SES-940) and any other deadline or close rule keep running; a session that another rule has already begun
  closing owes no second close (OT-SES-241). In particular, if the application's refresh callback throws while the
  `REFRESHED` write is still not taken by the transport (OT-SES-260), the server MUST close the session `internal-error`
  at once (without waiting for `REFRESHED` to be taken, for `terminalWriteDeadline`, for `rejudgeDeadline`, or for the
  30 s of this rule); the close cancels every call (OT-SES-241). (Points P142 and P148.)
- **OT-SES-946 (a message the peer does not take).** A server MUST bound every `MESSAGE` that it
  writes on an operation stream, and every write of a REST response, other than the file of a `file-download`
  (OT-SES-329), by one deadline, so that a handler
  or a hub that waits for a peer that does not read cannot hold its operation slot for the life of the session. The
  deadline is 60 s by default, and a server may be built with another value for an operation, the option
  `messageWriteDeadline`, which replaces the default for that operation alone. The value MUST be greater than zero, and a
  server MUST refuse any other before it serves: no value turns the deadline off. It is counted on the session clock (on
  REST, the same monotonic clock).
  - **Start and stop.** The time of a `MESSAGE` starts when the handler or the hub hands it over for writing, or when the
    transport has taken the `MESSAGE` before it on that stream, whichever is later. It starts again at each part of
    the `MESSAGE` that the transport takes, and stops when the transport has taken the whole, as OT-SES-945 defines it. It
    is so a limit on the time in which nothing is read and not on the whole `MESSAGE`: a peer that goes on reading it at
    the minimum rate of OT-SES-947 keeps the stream, within the limit that OT-SES-943 states. A server MUST write in the
    parts of OT-SES-947, on REST too, so that it learns of a part taken before the whole is. A handler that writes
    nothing has no time running.
  - **Waiting counts.** On the WebSocket the time runs while the `MESSAGE` waits behind a frame of another stream, a part
    taken of that frame being no progress of this one, and
    while the peer has paused (OT-SES-931), which the server cannot see. So the pause of a live peer can end another
    stream, together with the wait before or after it, and one of 60 s in which nothing is taken ends the connection
    (OT-SES-943). A host that expects such pauses raises the deadline, and with it lowers `minimumResponseRate` and raises
    `minimumResponseRateAfter`, because a frame that a pause makes late is otherwise ended by OT-SES-947; a client on a
    slow link must lower its own `minimumResponseRate` and raise its own `minimumResponseRateAfter` and
    `messageWriteDeadline` too (OT-SES-510).
  - **The end on a session.** The server cancels the handler and resets the stream with `timeout` (OT-SES-500), sends no
    `PROBLEM`, writes no further frame on the stream (OT-SES-501) and releases its operation slot (OT-SES-951) at the
    reset, whether or not the handler has returned. The session goes on. On the WebSocket a `MESSAGE` that has not
    started is discarded, and one that is on the wire is finished before the `RESET`. When nothing of the frame on the
    wire was taken for the whole of the deadline, OT-SES-943 ends the connection at the same moment, with no `RESET`.
  - **REST.** The deadline bounds each write of every response: the whole response of a `unary`, a `client-stream` or a
    `file-upload`, a response that is a problem, whatever the operation, and each `MESSAGE` and the final `END` or `PROBLEM`
    of a `server-stream`. A response to a request that names no operation has the default. The time starts when the server
    decides to write, or when the transport has taken the write before it, whichever is later, starts again
    at each part of the write that the transport takes, and stops when it has taken the whole, as OT-SES-329 says for REST. When it passes, the server cancels a handler that still runs and
    aborts the response (OT-SES-822) without waiting for the handler to return; the connection's other requests on HTTP/2
    and HTTP/3 go on. A shorter bound that another rule sets, the `terminalWriteDeadline` of OT-SES-824, OT-SES-825 and OT-SES-835, ends the
    response first. A client that takes a little within each deadline is ended by the minimum rate of OT-SES-947.
  - **What it does not bound.** A terminal frame on a session (OT-SES-944), the `PROBLEM` of a re-judge (OT-SES-259), a `PUSH`, whose
    queue OT-SES-613 bounds, a control frame (OT-SES-945) and what a client writes. On the WebSocket OT-SES-943 still
    bounds such a frame while it is on the wire. (Point P145.)
- **OT-SES-947 (the minimum rate of what a client takes).** A server MUST end a call whose peer takes what the server
  writes slower than a minimum rate, on every transport, whether the call has a credential or not. Judged are every
  `MESSAGE` and every `DATA` that a server writes on an operation stream, and every write of a REST response, a download
  included. The rate is the option `minimumResponseRate`, 240 bytes in a second by default, and the least time that a
  part has is `minimumResponseRateAfter`, 5 s by default. An operation may have a value of its own for each. Both MUST
  be greater than zero, and `minimumResponseRateAfter` at most 60 s, as for an upload (OT-SES-336); a server MUST refuse
  any other value before it serves, and no value turns the rule off.
  - **Parts.** A server MUST give the transport what it writes in parts of 14,400 bytes, 60 s at the default rate, only
    the last part of a frame or of a write of a REST response being smaller, and MUST see when each has been taken. What
    taken means is in OT-SES-329, OT-SES-943 and OT-SES-945. On the WebSocket it waits for each part before it writes
    the next (OT-SES-943). On WebTransport and REST several parts may be outstanding at once, so that a link with a long
    round trip is not held to one part for each. What bounds them is, on WebTransport, the stream and connection credit
    of QUIC (OT-SES-351); on REST, the flow-control credit of HTTP/2 (RFC 9113 section 5.2) or of QUIC under HTTP/3 (RFC
    9000 section 4), and on HTTP/1.1 the window of TCP, with what the HTTP stack of the server buffers. The caps of
    OT-SES-930 are those of the WebSocket, except that the `DATA` of a file on WebTransport with send buffering off
    (OT-SES-945) also stay within the window and within the half of the per-session byte budget that OT-SES-335 sets.
  - **The moment a part is due.** The time of a part starts when it is handed to the transport, or when the part before
    it on that stream was taken, whichever is later. With `now` that moment, `n` the bytes of the part and `previousDue`
    the moment that the part before it on that stream was due (`now` for the first part):

    ```text
    due = max(now + max(minimumResponseRateAfter, n / minimumResponseRate),
              min(previousDue, now + 273 s) + n / minimumResponseRate)
    ```

    A peer that was faster than the rate so has some time in hand, and never more than the fixed 273 s, which are 65,536
    bytes at 240 bytes in a second. The time in which the server has nothing to write, because its handler has given
    nothing, is never held against the peer, and neither is the time in which a frame waits in the server behind
    another.
  - **Below the rate.** The peer is below the rate when a part is taken after the moment it was due. A part that is not
    taken at all is not judged here: the peer that takes nothing has the 60 s of OT-SES-329, OT-SES-943 and OT-SES-946.
    So this rule finds the peer that takes a little just inside each of those limits. It comes before them: a part taken
    below the rate starts them again, and does not save the call.
  - **The end.** The server ends the call as OT-SES-946 does: on a session it cancels the handler and resets the stream
    with `timeout`; on REST it cancels the handler and aborts the response (OT-SES-822). On the WebSocket the `RESET`
    follows the frame on the wire, and a further part of that frame below the rate ends the connection (OT-SES-943). A
    call whose handler has returned or failed, and of which at most a terminal frame is left to write, is not ended.
  - **The host's own rate.** Where the HTTP stack of a host enforces a minimum rate of its own on what it writes and
    lets it be turned off for one request, it MUST be off for a request that this rule judges, and for the upgrade of a
    WebSocket. Where the stack has it only for the whole server, as for HTTP/2 and HTTP/3 on some stacks, an
    implementation MUST NOT turn it off by itself, because the other endpoints of the host rely on it. Its documentation
    says that such a rate exists, how a host turns it off, and that it can end a whole connection before this rule ends
    one call.

  A `PUSH` is not judged: the queue of its channel bounds it (OT-SES-613). (Point P146.)

## 12. Limits

A server MAY set a limit lower than its default, never higher than the ceiling. The message limit is fixed at 4 MiB in
protocol 1 in both directions: a server may lower it with the option `messageLimit`, for every operation or for one,
never raise it, so a client knows the largest
message it can meet without reading anything (a catalog field may carry per-operation limits later). The keep-alive
rows, the file message limit row and the per-call rate-limit timeout row also name a floor (0 for `rateLimitTimeout`). A configured value below that floor, or above the row's ceiling,
is refused before serving (for the client's `handshakeTimeout` row, before opening a session): option validation fails
at construction with an error, and the server does not serve (or the client opens no session). That
refusal is not a session close code.

| Limit | Default | Ceiling | At the limit |
| --- | --- | --- | --- |
| payload of a `MESSAGE` or a `DATA`, and a REST body of one value (the operation's message limit, `messageLimit`) | 4 MiB | 4 MiB | `PROBLEM` 413 `payload-too-large` and `STOP_SENDING` `too-large` (client to server); reset `too-large` (server to client); REST: 413; zero or less, or above 4 MiB: refused before serving |
| all frames of the client direction of one `client-stream` call after the `OPEN` (`clientStreamLimit`) | 64 MiB | none | `PROBLEM` 413 `payload-too-large` and `STOP_SENDING` `too-large`; REST: 413; zero or less: refused before serving (OT-SES-355) |
| payload of `HELLO`, `AUTHENTICATE`, `AUTHENTICATED`, `REFRESH`, `REFRESHED`, `OPEN` | 16 KiB | 16 KiB | session close `protocol-violation` (control); reset `too-large` (`OPEN`) |
| payload of `PUSH` | the message limit (4 MiB) | 4 MiB | refused to the hub that sends it, never queued (OT-SES-613) |
| payload of `PROBLEM` | 64 KiB | 64 KiB | the sender truncates nothing: it sends 500 `internal-error` instead |
| token | 8 KiB | 8 KiB | session close `protocol-violation` (OT-SES-111); on REST 401 `unauthenticated` (OT-SES-830) |
| operation streams open at once per session | 98 | | reset `refused` (OT-SES-951) |
| sessions held at once (`maxSessions`) | none: a required option of at least 1 | | `503`, no body, at the CONNECT or the upgrade (OT-SES-005) |
| held input and unstarted calls of a session that ended (`heldInputDeadline`) | 5 s | 30 s | dropped (OT-SES-266) |
| a `WT_SESSION_GONE` reset with no end of the session (fixed, no option) | 5 s | | the call ends `internal-error` (OT-SES-266); on the control stream, the session closes `protocol-violation` (OT-SES-201) |
| bytes buffered per session, received and queued to send (the per-session byte budget, `sessionBufferBytes`; a held frame counts its payload plus 64 bytes, a `MESSAGE` or an `OPEN` that has been read its payload plus 64 bytes for each value in it, OT-SES-353) | 16 MiB | 16 MiB | over the budget, not at it: when a frame or a message would take the total past the budget, close `overloaded` (OT-SES-930, OT-SES-353); a total equal to the budget is allowed; the count of queued bytes of a transport that reports only that is part of the total, and a frame waits from half of the budget on (OT-SES-932) |
| payload of one operation stream read and not yet taken by the application, WebSocket | the operation's message limit | the operation's message limit | reset `overloaded` (OT-SES-930); on a `file-upload` or a `file-download`, the receiver pauses reading the connection (OT-SES-931) |
| bytes held in the QUIC stack's send buffer after a write is taken under send buffering (OT-SES-945) | outside this table: the stack MUST bound them (OT-SES-351 applies with send buffering on or off; a stack with no bound of its own does not meet OT-SES-351) | none named here | not charged to `sessionBufferBytes` or to a client-channel queue (OT-SES-613) |
| payload of the control stream read and not yet judged, WebSocket | 16 KiB | 16 KiB | close `overloaded` (OT-SES-930) |
| streams accepted and not yet resolved or refused, WebSocket | the operation cap plus 2 (100 by default) | | close `overloaded` (OT-SES-930) |
| operation streams that a side reset and whose answer it has not read, WebSocket (fixed, no option) | 1,024 | 1,024 | close `overloaded`, instead of the `RESET` that would be the 1,025th (OT-SES-923) |
| calls queued in a client channel | 1,024 calls or 4 MiB | | `PROBLEM` 503 `client-too-slow` (OT-SES-613) |
| `HELLO` and `AUTHENTICATE` after the session is established, and the transport taking the server's answering `HELLO` (OT-SES-211, OT-SES-222) | 10 s | | close `handshake-timeout` |
| a refusing `PROBLEM` 401 after a taken answering `HELLO`, from when the transport write starts (fixed, no option) (OT-SES-221) | 5 s | | close `overloaded` (on WebTransport, code 7 with reason `overloaded` and the 2 s of OT-SES-240; on the WebSocket, the abort of OT-SES-943) |
| validation of `AUTHENTICATE`, from the call of the validator (`credentialValidationDeadline`) | 10 s | 30 s | close `internal-error`; the result is discarded; no control `PROBLEM` (OT-SES-227); zero or less, or above 30 s: refused before serving |
| client handshake budget from session establishment (`handshakeTimeout`, OT-SES-228) | 10 s | 30 s | close `handshake-timeout` and fail immediately (keeping a refusing `PROBLEM` 401 if already read); zero or less, or above 30 s: refused before opening a session |
| a whole `OPEN` after a stream opened, on the WebSocket after the first byte of its message | 10 s | | reset `timeout` (OT-SES-510) |
| rate of a started frame at the server (on the WebSocket the clock starts on the first byte of the message, counted bytes exclude the stream id), of the whole request of a `unary`, a `server-stream` or a `file-download` from its `OPEN` to its `END`, and of a REST body, over the last 20 s counted (`minimumUploadRate`, judged after `minimumUploadRateAfter`) | at least 240 bytes in a second, judged after 5 s | the row of the upload rate | session: reset `timeout`, on the control stream close `protocol-violation`; REST: 503 `unavailable` (OT-SES-510) |
| rate of a started frame received by a client on a session (`minimumResponseRate`, `minimumResponseRateAfter`, 14,400-byte parts of header + payload excluding the WebSocket stream id, on the WebSocket the clock starts on the first byte of the message, at most 273 s in hand; no progress: `fileNoProgressTimeout` for a download, `messageWriteDeadline` otherwise, restarted only when a 14,400-byte part completes; client pause not counted) | at least 240 bytes in a second, 5 s; 60 s without a completed part | the rate: none; the time: 60 s; no progress: none | reset `cancel`, on the control stream close `protocol-violation`; zero or less, or `minimumResponseRateAfter` above 60 s: refused before opening a session (OT-SES-510, OT-SES-947) |
| quiet REST `client-stream` request body without progress (fixed, no option) | 60 s | | 503 `unavailable` (OT-SES-510) |
| credential lifetime (from the moment the server accepted the token; for an anonymous session, from the send of `AUTHENTICATED`, OT-SES-226; for a REST call without a token, from the moment the server accepted the request, OT-SES-824) | 1 h | 24 h | the expiry of OT-SES-224; below 30 s or above 24 h: refused before serving |
| grace after the credential's expiry | 5 s | 30 s | close `auth-expired` (OT-SES-225); on REST the call ends (OT-SES-823, OT-SES-824) |
| re-judge of one live stream after an accepted `REFRESH` | 5 s | 30 s | reset `internal-error`; no `PROBLEM` (OT-SES-259) |
| a terminal frame the server writes itself on an operation stream, from the decision to write it, or from when the `MESSAGE` or `DATA` before it was taken if that is later | 5 s | 30 s | reset `internal-error`; the operation slot is released (OT-SES-944) |
| the end of a REST call whose token expired or was revoked, or whose anonymous lifetime passed, or whose request timeout passed (OT-SES-825), from the decision to end it (`terminalWriteDeadline`) | 5 s | 30 s | the handler is abandoned; before the status the 401 (or the 503 of OT-SES-825), aborted when not taken within one further `terminalWriteDeadline`; after the status the response is aborted; zero or less, or above 30 s: refused before serving (OT-SES-824) |
| a REST call's request timeout (`requestTimeout`, OT-SES-825, OT-SES-826) | none | 4,294,967,294 ms | 503 `unavailable`; the infinite value disables it; any other value of zero or less, or above the ceiling: refused before serving |
| validation of one `REFRESH`, and the refresh policy hook (`credentialValidationDeadline`) | 10 s | 30 s | close `internal-error`; the result is discarded; no control `PROBLEM` (OT-SES-261) |
| validation of a REST request's credential (`credentialValidationDeadline`, OT-SES-835) | 10 s | 30 s | no handler in any of these cases. Client abort: validator cancelled, late result discarded, no answer. The validator returns the subject inside the deadline and the token was revoked meanwhile: 401 `unauthenticated` (OT-SES-824). The deadline passes or the validation ends without a result: validator cancelled, late result discarded, 500 `internal-error` (`detail` null, `Cache-Control: no-store`). The 401 or the 500 is aborted if not taken within one `terminalWriteDeadline`; zero or less, or above 30 s: refused before serving |
| optional per-call rate-limit check (`rateLimitTimeout`; 0 disables the timeout; `failureModeDeny` default `false`) | 20 ms | none | lets the call through when `failureModeDeny` is `false`, or `PROBLEM` 500 `internal-error` (`detail` null) when `failureModeDeny` is `true`; below 0: refused before serving (OT-SES-317, OT-SES-803) |
| time since the last accepted `REFRESH` | 5 s | | `PROBLEM` 429 `too-many-calls` on the control stream |
| `REFRESH` frames in sixty seconds | 10 | | close `overloaded` (OT-SES-256) |
| idle timeout, WebTransport and WebSocket (`idleTimeout`) | 30 s | 1 h | below 30 s or above 1 h: refused before serving (OT-SES-021). At the timeout, the connection closes with no session close code (on the WebSocket, OT-SES-940) |
| keep-alive interval, WebTransport and WebSocket (`keepAliveInterval`) | 10 s, and in use at most one third of the client's advertised idle timeout, or 10 s where it cannot be seen, as on every WebSocket | one third of `idleTimeout` | below 1 s or above one third of `idleTimeout`: refused before serving (OT-SES-021, OT-SES-940) |
| time since any byte was received, WebSocket (`idleTimeout`); the side's own pause is not counted (OT-SES-931); deferred while a data frame of the side is outstanding whose write started, or of which a part was taken, less than one `idleTimeout` ago, and starts afresh when that frame is taken whole, in both cases only for a frame outstanding for at least 1 s | 30 s | 1 h | the side closes the connection; the close frame carries no code (OT-SES-940) |
| a message that is still not whole after it was found below the minimum rate, whatever the state of its stream, or after the 10 s of its `OPEN`, or that has brought no whole stream id since its first byte, WebSocket (`idleTimeout`) | 30 s | 1 h | the same close (OT-SES-940) |
| time between two pings or unsolicited pongs of a client that has paused reading, WebSocket (`keepAliveInterval`) | 10 s | 10 s | none at the client; the server's silence timer runs on (OT-SES-931, OT-SES-940) |
| time without a part taken of a frame that a server is writing to the WebSocket, whatever pings come (`fileNoProgressTimeout` for a frame of a `file-download`, `messageWriteDeadline` for any other; a frame of the control stream has its own row) | 60 s | none | the server aborts the transport with no close frame and reports the session closed `overloaded` (OT-SES-943) |
| the same on either side, and at the same time the time since the peer's last ping or pong (the side's own pause is not counted) (`idleTimeout`) | 30 s each, both passed | 1 h | the same abort (OT-SES-943) |
| `AUTHENTICATED`, or the `PROBLEM` 403 `subject-changed`, that the WebSocket has not taken, from the decision to write it (queue wait included), whatever pings come | 30 s | | the same abort (OT-SES-943) |
| a `REFRESH`, `REFRESHED`, `DRAIN`, or other post-readiness control `PROBLEM` of OT-SES-945 that the WebSocket has not taken, from when the transport write starts (not from the decision to write, and not including queue wait), whatever pings come | 30 s | | the same abort (OT-SES-943); the answering `HELLO` is OT-SES-222; a client's `HELLO` and `AUTHENTICATE` are OT-SES-228; a refusing `PROBLEM` 401 after a taken answering `HELLO` is the 5 s of OT-SES-221 |
| time without a part taken of a `MESSAGE` that a server writes, or of a write of a REST response, the final `END` or `PROBLEM` included, the file of a `file-download` excepted (`messageWriteDeadline`) | 60 s | none | session: reset `timeout` (on the WebSocket the connection, when it is the frame on the wire, OT-SES-943); REST: the response is aborted; zero or less: refused before serving (OT-SES-946) |
| pongs that a side holds and has not started to write | 1 | 1 | the answer to the latest ping replaces it (OT-SES-940) |
| a post-authentication frame written on the control stream (`AUTHENTICATED`, `REFRESH`, `REFRESHED`, a control `PROBLEM` after readiness including `PROBLEM` 403 `subject-changed`, `DRAIN`) that the transport has not taken, from when the transport write starts (fixed, no option; the answering `HELLO` is the handshake-deadline row; a refusing `PROBLEM` 401 after a taken answering `HELLO` is the 5 s row of OT-SES-221; a client's `HELLO` and `AUTHENTICATE` are OT-SES-228) | 30 s | | close `overloaded` (on WebTransport, code 7 with reason `overloaded`; on the WebSocket, written ahead of queued operation data, and ended by the abort of OT-SES-943) (OT-SES-945) |
| sending a WebSocket close frame, the one a side starts or the one that answers | 2 s | | the side closes the connection without a close frame (OT-SES-942) |
| sending a WebTransport close capsule and ending the peer's CONNECT direction, on every session close the side starts (whatever send buffering) | 2 s | | reset the sending direction if needed, `STOP_SENDING` `WT_SESSION_GONE` if the peer's direction is open; the session slot of OT-SES-005 is free; if the connection holds no other session the server closes it; the side's report of the close does not wait (OT-SES-240) |
| ending CONNECT after learning the peer closed the WebTransport session (capsule, FIN or reset) | 2 s | | reset the sending direction if needed, `STOP_SENDING` `WT_SESSION_GONE` if the peer's direction is open; the session slot of OT-SES-005 is free; if the connection holds no other session the server closes it; the side's report of the peer's close does not wait (OT-SES-240) |
| operation message limit of a `file-download` or `file-upload` | 4 MiB | 4 MiB | a configured value below 98,304 bytes is refused before serving (OT-SES-328) |
| the files of a `file-download` or `file-upload` | the operation's `file`, lowered by `fileLimits` | the operation's `file` | OT-SES-325 (upload), 500 `internal-error` (download, OT-SES-324); a `fileLimits` value above the catalog's: refused before serving |
| payload of the `DATA` of one file stream written and not yet taken, WebTransport with send buffering off | 131,072 bytes at the start, growing as the connection allows, or one larger `DATA` | half of the bytes buffered per session, for all file streams of the session together, and never more than the budget has free | the next `DATA` waits, never a close; a chunk that alone would pass the half is split (OT-SES-335) |
| rate of a `file-upload` over the last 20 s counted (`minimumUploadRate`, judged after `minimumUploadRateAfter`; the 20 s fixed) | at least 240 bytes in a second, judged after 5 s | the rate: none; the time: 60 s | session: reset `timeout`; REST: 503 `unavailable`; zero or less, for the rate or the time, or a time above its ceiling: refused before serving (OT-SES-336) |
| rate at which a client takes a `MESSAGE`, a `DATA` or a REST response (`minimumResponseRate`; the least time of a part `minimumResponseRateAfter`; parts of 14,400 bytes and at most 273 s in hand, both fixed) | at least 240 bytes in a second, 5 s | the rate: none; the time: 60 s | session: reset `timeout`; REST: the response is aborted; zero or less, for the rate or the time, or a time above its ceiling: refused before serving (OT-SES-947) |
| `multipart/form-data`: header fields of one part (fixed, no option) | 16 fields and 16,384 bytes | | 413 `payload-too-large`, `part-headers-too-large` (OT-SES-816) |
| `multipart/form-data`: the preamble, and the epilogue (fixed, no option) | 16,384 bytes each | | 413 `payload-too-large`, `preamble-too-large` or `epilogue-too-large` (OT-SES-816) |
| `multipart/form-data`: a delimiter line after its boundary (fixed, no option) | 100 bytes | | 413 `payload-too-large`, `delimiter-too-long` (OT-SES-816) |
| a `file-upload` or a `file-download` without progress (the no-progress timeout `fileNoProgressTimeout`) | 60 s | none | session: reset `timeout`; REST: 503 `unavailable` before the status, the response aborted after it; a client that has paused for a download: reset `cancel`; zero or less: refused before serving (for the client, before opening a session) (OT-SES-329) |
| nesting of a value | 64 | 64 | `protocol.md` OT-WIRE-600 |

- **OT-SES-950.** A server MUST enforce every limit of the table except the `handshakeTimeout` row and the client
  started-frame row at the stated point and with the stated refusal, before it allocates for the thing it refuses; a
  client MUST enforce the `handshakeTimeout` row (OT-SES-228), and for what it receives the client started-frame row
  (`minimumResponseRate`, `minimumResponseRateAfter`, `messageWriteDeadline`, `fileNoProgressTimeout`, OT-SES-510) and
  that of a message that is not whole (OT-SES-940), and refuse an out-of-bounds value before opening a session.
- **OT-SES-951.** The protocol layer, not the transport, refuses an operation stream over the cap, with `refused`. The
  transport's stream allowance per session MUST therefore be at least the operation cap plus two (the control stream,
  and the stream the protocol layer refuses): with the WebTransport layer's default of 100 streams per session, which
  counts the control stream and resets a stream beyond it with an HTTP/3 error rather than `refused`, the operation cap
  is 98.
- **OT-SES-952 (one default and one setting for every transport).** A limit has one default, the same bounds and one
  option on WebTransport, on the WebSocket and on REST, and it is set once: a server takes its limits from one object,
  `openTransportLimits`, whose members are the options that this section names, and gives it to every transport that it
  serves. A server MAY override a limit for one transport, with the optional members `webTransport`, `webSocket` and
  `rest` of that object, each of which holds the same options. No override is needed: without one the transports behave
  alike. The value in force for a call is the first of these that is set:
  1. the value of the operation, for the limits that an operation can have: `messageLimit`, `clientStreamLimit`,
     `fileNoProgressTimeout`, `messageWriteDeadline`, `minimumUploadRate`, `minimumUploadRateAfter`,
     `minimumResponseRate`, `minimumResponseRateAfter` and `requestTimeout` (`fileLimits` exists for an operation only).
     `requestTimeout` is REST only (OT-SES-825, OT-SES-826): a `server-stream`, `file-download`, `client-stream` or
     `file-upload` takes item 1 only and never falls back to items 2–3; a `unary` call uses this list as usual;
  2. the override of the transport;
  3. the shared value;
  4. the default.

  Each value is held to the bounds of its row wherever it is set, and a bound that depends on another limit, as that of
  `keepAliveInterval` on `idleTimeout`, or on the operation, as the floor of the message limit of a file, is judged on
  the values in force. A value outside them is refused before serving. `maxSessions` has no override, because it counts
  the sessions of all transports together (OT-SES-005). A row that says fixed has no option on any transport. A client
  uses the same names, defaults and bounds for the limits that it has. (Point P146.)

### 12.1 Where the transports differ

The transports differ only in this list, and each difference is one that the transport itself makes or that the list
names as an exception.

| Limit | Where | Why |
| --- | --- | --- |
| `idleTimeout`, `keepAliveInterval` | the sessions | HTTP has no ping during a response on HTTP/1.1, and on HTTP/2 and HTTP/3 it belongs to the connection, which is the host's |
| quiet `client-stream` without progress (60 s) | REST | REST has no keep-alive pings (OT-SES-510) |
| `requestTimeout` | REST | a session has no whole-call request timeout of this kind (OT-SES-825, OT-SES-826) |
| the wait for a whole `OPEN`, 10 s | the sessions | on REST the time for the request header fields is the host's |
| `sessionBufferBytes`, `heldInputDeadline`, `rejudgeDeadline`, the handshake, the control stream, `REFRESH`, the client channel, the operation streams of a session | the sessions | a REST call has no session; the number of its requests on one connection is the host's |
| send buffering off for the stream of a file (OT-SES-945) | WebTransport | exception: the others have no such switch |
| the close at the budget for a transport that reports only a count (OT-SES-932) | the WebSocket | exception: it caps memory, not speed |
| the full buffer of a stream that carries no file | the WebSocket resets it `overloaded` (OT-SES-930); the others hold it back by flow control | RFC 6455 has no flow control for a stream |
| the rate of a started frame, and a message that is not whole | not at a side on the `WebSocket` interface of a browser | the interface delivers only whole messages (OT-SES-940) |
| what ends for a frame that is not taken | the WebSocket and HTTP/1.1 lose the connection, the others the one stream | one ordered byte stream carries everything |
| what a server sees of a part taken | on WebTransport with send buffering off, the peer's acknowledgement; elsewhere what the operating system or the local stack accepted | the interfaces of the transports |
| a minimum rate of the host's own HTTP stack | HTTP/2 and HTTP/3, on some stacks | it can be turned off only for the whole server (OT-SES-947) |
| `multipart/form-data` limits; ids that wait for a `RESET`; one held pong; the times of `WT_SESSION_GONE` and of a close | the one transport that has the thing | |

## 13. Reconnecting and versions

- **OT-SES-960.** Nothing resumes. A client whose session ended opens a new session (section 2.2), opens again the client
  channels and the record hubs it follows (each record's first message resynchronises it) and repeats a call only when
  it was `refused` (OT-SES-502). A unary `GET` whose answer was lost MAY be repeated; any other call whose answer was lost
  MUST NOT be repeated automatically: its effect is unknown, and the protocol has no idempotency key. A client that
  reconnects by itself attempts at once after a session that lasted 60 s or more, and after any other attempt waits 5 s,
  10 s, 20 s, 40 s and then 60 s, one step more for each such attempt in a row, counted from the end of the session or
  from the failure of the attempt: an attempt that never opens a session (a refused CONNECT or upgrade, a 503 or 429, a
  failure of the transport) counts as one. A session lasts from the moment the client read `AUTHENTICATED` until its end.
  A connection that the application asks for resets the count. So a server that ends every session at once, answers
  every connect with 503, or sends a lifetime of one microsecond, costs the client one attempt and one token request in
  5 s at most. (Point P131.)
- **OT-SES-961.** A protocol change is a new protocol token (section 2.3). A catalog minor may add operations, hubs and
  types (OT-CAT-100); a client and a server of different minors of one major interoperate (OT-SES-210).

## 14. Security considerations

- **Anonymous operations.** An operation whose effective `security.roles` is `null` (its own, its hub's or its service's, `catalog.md`
  OT-CAT-120 and 121) is reachable by anyone who can reach the server, with no credential to revoke or to rate by.
  Every limit
  of section 12 applies to it unchanged (OT-SES-226): the sizes, the deadlines, the message and stream caps and the rate
  limit. Every call keeps a minimum rate in both directions (OT-SES-336, OT-SES-510, OT-SES-947), because its expiry
  (OT-SES-226, OT-SES-824) alone would let a client that sends or takes a few bytes at a time hold a call for an hour by
  default. A server that serves anonymous operations SHOULD limit them by something other than a principal (the session
  for an anonymous session, the client address or another key of its choosing for a REST call), and SHOULD NOT let a
  limit keyed by principal be skipped because there is none; the key is the server's choice and no conformance run tests
  it. Disabling anonymous sessions (`allowAnonymous = false`) gates only null-token `AUTHENTICATE` (OT-SES-226) and
  does not block unauthenticated REST requests (no `Authorization` header) to `roles: null` operations (OT-SES-830). Because
  OT-SES-317 runs after authentication and authorization, it does not limit calls refused with 401 or 403 and does not
  bound token validation on REST. Its default fail-open mode (`failureModeDeny` `false`, point P140) favors
  availability when a rate-limit backend fails or exceeds `rateLimitTimeout` (default 20 ms); operators that require
  strict enforcement set `failureModeDeny` `true` (500 `internal-error`), and setting `rateLimitTimeout` to 0 disables
  the wait bound and leaves calls waiting on the backend. The order of judging is not changed by the marker: an `OPEN` is still resolved (OT-SES-310) and its parameters
  read (OT-SES-311) before the session is judged (OT-SES-316), so an anonymous caller learns of a path or an operation
  that is unknown or not allowed the same way an authenticated one does.
- **Fail-closed default (`roles: []`).** In a `1.0` catalog, omitting `service.security` defaults to `roles: []`, and `roles: []` denies
  every caller: an unauthenticated caller receives 401 `unauthenticated` (OT-SES-316, OT-SES-830) and an authenticated
  caller receives 403 `forbidden` (OT-SES-312), even if the principal holds other roles. There is no "any authenticated
  user without roles" state, so a forgotten role declaration fails closed rather than opening an operation. A hub and a
  service may have `roles: null` (`catalog.md` OT-CAT-120), and an operation that a minor version adds where it
  would inherit it from a released hub or service states its own roles (`catalog.md` OT-CAT-100). In a catalog of format `1.1` an operation with roles stated nowhere is
  refused (`roles-missing`, OT-CAT-121).
- **Operations without a REST route.** A REST request for an operation that does not list `rest` is 405 before the
  credentials are judged (OT-SES-803), so any caller who can reach the server learns that such an operation exists. Leaving a
  session-only operation out of the OpenAPI document (10.7) hides nothing and is no access control: its key is in every client
  generated from the catalog, and the session judges every call of it as section 5.2 says.

- **Size and time.** Every frame length is checked before its payload is read (OT-SES-101), every payload is read by a
  strict reader with the depth limit of OT-WIRE-600, and every wait of the server has a deadline (section 12), except
  the per-call rate-limit check when the operator sets `rateLimitTimeout` to 0 (OT-SES-317), so a peer
  that sends slowly, partially or too much holds a bounded amount of memory and time. A REST call may also end at its
  configured `requestTimeout` (OT-SES-825, OT-SES-826). A server also applies the caps of
  its WebTransport layer (connections, sessions per connection, pending requests and streams, bytes per connection).
- **Authentication.** The bearer credential of a session or of a REST request never travels in a URL, a header of a
  session request or a cookie (OT-SES-013; a token that an anonymous link carries as a path parameter is the subject of
  OT-SES-970): a URL is logged by proxies and servers, and a cookie of a WebSocket upgrade is sent by the browser to any
  page that opens one (cross-site WebSocket hijacking). A session authenticates inside TLS before any call; a refused
  or late authentication closes it (OT-SES-221, 222), a stalled answering `HELLO` closes `handshake-timeout` at the
  handshake deadline (OT-SES-222), and a refusing `PROBLEM` 401 the peer does not take after that `HELLO` was taken
  closes `overloaded` at 5 s (OT-SES-221); a server that is silent during the handshake cannot hold a client
  past its budget (OT-SES-228); a client whose token provider returns null sends a null token, never an empty one,
  and the server decides whether to serve it as anonymous (OT-SES-226); a validator that does not return, or that throws, closes it
  `internal-error` with the code name only and no `PROBLEM`, and its late result is discarded (OT-SES-227); it ends at
  its credential's expiry or revocation unless renewed (OT-SES-225), and an authenticated REST call ends at its token's
  expiry or revocation too, and one without a token at the maximum credential lifetime (OT-SES-823, OT-SES-824), or at its
  request timeout (OT-SES-825), except that a response already being written that OT-SES-824 or OT-SES-825 lets
  complete has `terminalWriteDeadline` to do so, and bytes already accepted by the transport, or a response already
  complete at the decision to end the call when the server cannot tell it was not taken or can no longer withdraw it,
  may still reach the client; REST credential validation is bounded by `credentialValidationDeadline` (OT-SES-835),
  except that OT-SES-825 wins when the request timeout passes first. A bearer token is replayable by whoever holds it:
  its lifetime is the defence, and a server MUST NOT accept `HELLO`, `AUTHENTICATE`, `REFRESH` or any stream in QUIC
  0-RTT data, which an attacker can replay.
- **Refresh.** A refresh renews a session only for the same subject (OT-SES-252); another subject closes the session
  (OT-SES-254), so a stolen session cannot be carried over to, or taken over by, another person's token. A refresh must
  move the expiry forward and, by the default policy, carry a later `iat`, so an old or replayed token cannot shorten or
  reset a session and one long-lived token cannot renew it forever; a token with neither `iat` nor `exp` can still be
  replayed once per cap period by whoever holds it, which a bearer token always allows. The rate limit is judged before
  any validation, so it bounds the validation work one session can cause (OT-SES-252, 256). A `REFRESH` from another
  session of the same subject is accepted: its holder could `AUTHENTICATE` with it anyway, and TLS protects the frame;
  binding a token to its holder (DPoP) is the later answer. The role gate and the record read check are re-run for the
  streams that live on after a refresh (OT-SES-253), so a renewed principal with fewer rights loses what it may no
  longer hold. The re-judge is bounded (OT-SES-259): the `PROBLEM` is written only after the cancelled handler has
  returned, and a handler that does not return, or a peer that never reads, cannot hold the control loop or session
  teardown. The validation of a `REFRESH` and the refresh policy hook are bounded (OT-SES-261): a validator that does
  not return, or a hook that does not return or throws, cannot hold the control loop past
  `credentialValidationDeadline`; the
  server discards a late result, does not replace the principal, and closes `internal-error` with the code name only
  and no control `PROBLEM`. A judged refusal stays that step's `PROBLEM` and the session stays open (OT-SES-255). A
  throw from the application callback after `REFRESHED` does not
  undo the credential and does not put the exception on the wire: the re-judge still runs and the session closes
  `internal-error` (OT-SES-260). A post-authentication control-stream write that the transport has not taken is bounded
  at 30 s on both sides and closes `overloaded` (OT-SES-945). A refusing `PROBLEM` 401 after a taken answering `HELLO`
  is bounded at 5 s (OT-SES-221). The answering `HELLO` itself is the handshake deadline (OT-SES-222). With send
  buffering on (the default), a control frame that fits the local send buffer is taken as soon as the stack accepts it,
  so those write bounds do not fire while the frame fits the send buffer; the remaining exposure is the stack's own send
  buffer (outside the session budget, section 12) and, for a close capsule the peer has not acknowledged and ended
  CONNECT for, the 2 s bound of OT-SES-240 (reset and `STOP_SENDING` as that rule states; the session slot is free then).
  The expiry is the token's own, never stretched by a validator's tolerance (OT-SES-224). The relative
  lifetimes make the schedule independent of the peers' clocks; the grace only covers the refresh in flight and is small.
- **Origin.** A browser always sends `Origin` with a WebTransport CONNECT and a WebSocket upgrade; checking it (OT-SES-012)
  stops another site's page from using a user's network position. A request without `Origin` is not a browser's and
  must authenticate like any other.
- **Certificates.** A browser accepts a WebTransport server whose certificate is not in the Web PKI only through
  `serverCertificateHashes`, for a certificate valid for at most 14 days; a deployment that relies on it rotates the
  certificate and the published hash before then. It is for development and closed networks: a production server has a
  Web PKI certificate.
- **Error hygiene.** A problem never carries a stack trace, an exception message, a path of the server, a store key, a
  token or another peer's text (OT-SES-402); a close reason is the code's name only (OT-SES-240).
- **Logging.** A server logs the operation key, the codes and the problem codes; it MUST NOT log a token or a payload,
  and it writes every peer-controlled string it does log (a key that named no operation, a protocol token) escaped, so
  that a control character cannot forge a log line. To escape a string is to write every C0 and C1 control character,
  U+2028, U+2029 and every character of general category Cf as `\uXXXX` (a character above U+FFFF as the two `\uXXXX` of its
  UTF-16 surrogates), and to write `\` as `\\`, so that a peer's text `\u000a` is not taken for an escape. A client does the same with the text of a problem
  (OT-SES-404): it writes `title`, `detail`, the messages and paths of `errors` and `type` escaped, and composes its own
  failure texts from the status and the protocol code only.
- **OT-SES-970 (what is logged of a path).** For every operation, of the path a server MUST log only the operation key,
  which is the route template (for example `reports/{token}`), and MUST NOT log the value of a path parameter or the raw
  path. A REST request whose path names no route MUST be logged without its path. A response of a `file-download`
  carries the headers of OT-SES-834. Deployments MUST redact raw path segments in the logs of a reverse proxy, the access
  logs of a host and traces. An anonymous `file-download` that is reached by a link carries its token as a path parameter (there is no
  query, OT-SES-802).
- **Session slots.** `maxSessions` bounds what a server holds (OT-SES-005), and a peer that opens that many sessions and
  keeps them alive locks out every other client, an anonymous one where an operation is anonymous (OT-SES-226). A server
  SHOULD also limit the sessions of one client address and of one principal below `maxSessions`; the key is the server's
  choice and no conformance run tests it. On the WebSocket a client that sends pings and takes nothing loses its
  connection, and with it its slot, 60 s after the last part it took (OT-SES-943); one that has nothing to take keeps
  its slot until its credential expires, and the same limits per address and per principal bound that.
- **Fan-out.** A client that stops reading its client channel costs the server at most the channel's queue
  (OT-SES-613); it is cut off, never waited for: the `PROBLEM` that cuts it off is bounded by OT-SES-944.

## 15. Examples

MessagePack session, catalog `conformance/scenarios/session.catalog.json`, `id` `0b9e3f2a-4c1d-4e8f-9a7b-1c2d3e4f5a6b`.
Every row is a case of `vectors/session.json`, which also holds the JSON forms.

| Frame | Bytes |
| --- | --- |
| `HELLO` `3.2` | `01 05 91 a3 33 2e 32` |
| `AUTHENTICATED` 300 s | `03 06 91 ce 11 e1 a3 00` |
| `END` | `12 00` |
| `OPEN` `v1/items/get/{id}` | `10 26 92 b1 76 31 2f 69 74 65 6d 73 2f 67 65 74 2f 7b 69 64 7d 91 d8 11 0b 9e 3f 2a 4c 1d 4e 8f 9a 7b 1c 2d 3e 4f 5a 6b` |
| `PROBLEM` 404 `unknown-operation` | `13 40 4e 95 c0 90 cd 01 94 b1` `unknown-operation` `d9 34` `https://opentransport.dev/problems/unknown-operation` |
| `RESET` `cancel` (WebSocket, stream 3) | `03 20 01 00` |
| `DATA` with the five bytes `%PDF-`, the same in both codecs | `15 05 25 50 44 46 2d` |

A unary `GET` on WebTransport, as the frames of one stream (`>` client, `<` server):

```text
> OPEN {"operation":"v1/items/get/{id}","parameters":{"id":"0b9e3f2a-4c1d-4e8f-9a7b-1c2d3e4f5a6b"}}
> END, FIN
< MESSAGE {"id":"0b9e3f2a-4c1d-4e8f-9a7b-1c2d3e4f5a6b","text":"first"}
< END, FIN
```

## 16. Closed lists

- **Frame refusal reasons** (sections 3 and 11): `non-shortest`, `under-read`, `frame-too-large`, `frame-length`,
  `unknown-frame`, `frame-order`, `missing-end`, `unknown-stream`, `text-message`; a payload refusal names a reason of
  `protocol.md` section 4 (`spec/slots.json` `reasons`).
- **Stream reset codes** (section 7.1): `cancel` 0, `refused` 1, `frame-error` 2, `too-large` 3, `timeout` 4,
  `overloaded` 5, `internal-error` 6.
- **Session close codes** (section 4.7): `done` 0, `protocol-violation` 1, `version-mismatch` 2, `unauthenticated` 3,
  `auth-expired` 4, `going-away` 5, `handshake-timeout` 6, `overloaded` 7, `internal-error` 8, `subject-changed` 9.
- **File details** (the `detail` of a file-transfer refusal, OT-SES-113, 114, 325, 343, 815, 816):
  - for 400 `invalid-data`: `data-before-head`, `unknown-part`, `request-not-first`, `missing-request`,
    `repeated-request`, `missing-close-delimiter`, `missing-content-disposition`, `missing-part-name`,
    `repeated-part-header`, `repeated-part-parameter`, `unquoted-part-parameter`, `extended-file-name`,
    `malformed-part-header`, `malformed-delimiter`, `invalid-utf8`, `non-canonical-text`, `file-name-length`,
    `file-name-character`, `file-name-reserved`, `malformed-content-disposition`, `repeated-content-disposition`,
    `too-many-files`, `too-few-files`, `file-too-short`, `file-too-long`, `negative-length`, `empty-data`;
  - for 413 `payload-too-large`: `file-too-large`, `files-too-large`, `part-headers-too-large`, `preamble-too-large`,
    `epilogue-too-large`, `delimiter-too-long`.
- **Problem codes** (section 6.2): `invalid-data`, `unsupported-media-type`, `query-not-allowed`, `token-in-url`,
  `unauthenticated`, `forbidden`, `unknown-operation`, `not-allowed`, `client-already-open`, `payload-too-large`,
  `validation`, `too-many-calls`, `internal-error`, `client-too-slow`, `unavailable`, `subject-changed`,
  `stale-credential`, `record-not-found`.
- **Local problem codes** (OT-SES-412; built by a client, never sent by a server, refused when read from the wire):
  `token-provider-failed`, `connection-lost`.

## Appendix A. Parity with SignalR authentication refresh (informative)

This appendix adds no rule. It maps each feature of the authentication refresh of ASP.NET Core SignalR in .NET 11 to
section 4.5, so that a reader who knows one knows the other; `docs/design/session-protocol.md` S5a gives the reasons.

| SignalR (.NET 11) | OpenTransport protocol 1 | Status |
| --- | --- | --- |
| `EnableAuthenticationRefresh` (server option, default off) | no option: every server implements `REFRESH` (OT-SES-257); a client that never refreshes gets the close at expiry | different (one behaviour, nothing for two peers to disagree on; P72) |
| `CloseOnAuthenticationExpiration` | always on: the session closes at expiry plus a grace (OT-SES-225); the grace length is the server option `expiryGrace` (default 5 s, at most 30 s) | different (no option to outlive the credential; P71) |
| `MaximumAuthenticationExpiration` | `maximumCredentialLifetime`, default one hour, at least 30 s and at most 24 h (OT-SES-224); also gives a token without an expiry a lifetime | different (the bounds are fixed) |
| `OnAuthenticationRefresh(AuthenticationRefreshContext)` returning false (403) | the refresh policy hook, check 5 of OT-SES-252: 403 `forbidden`, the session keeps its credential (OT-SES-255) | same |
| built-in same-user check (subject, name identifier or UPN, with the issuer) | check 3 of OT-SES-252: the subject and issuer (`sub` and `iss` for a JWT) | different (another subject also closes the session, OT-SES-254; P69) |
| `OnAuthenticationRefreshedAsync` hub hook | `onCredentialRefreshed` is an application callback, not a required wire behaviour (OT-SES-260): a refresh does not need it; a throw after `REFRESHED` leaves the credential committed, the re-judge still runs, and the session then closes `internal-error` with the code name only | different (an implementation surface; a throw is an internal failure, P73) |
| negotiate response reports the remaining lifetime | `AUTHENTICATED.expiresIn`, and `REFRESHED.expiresIn` after each refresh (OT-SES-221, 253), a relative `duration` | same |
| `/refresh` HTTP endpoint (connection token in the query, bearer header) | the `REFRESH` frame on the control stream (OT-SES-250), on WebTransport and the WebSocket alike | different (no second route, no token in a header the browser cannot set) |
| principal replaced in place; a running hub method keeps the old one | the same (OT-SES-253), plus the role gate and the record read check re-run on the streams that live on, which ends a stream the new principal may not hold | different (stricter: a stream can outlive many refreshes) |
| `UserIdentifier` (routing identity) never changes | the subject never changes (OT-SES-252, 254), so group membership and routing stay (OT-SES-253) | same |
| a failed refresh does not close the connection and is not retried | the same (OT-SES-255); the client may try again with a fresh token, backing off 5, 10, 20, 40 then 60 s (OT-SES-258) | same, except a different subject (P69) |
| client `AccessTokenProvider` called for every refresh | the client's token provider, asked for a fresh token for every `REFRESH`; a token is never sent twice (OT-SES-258) | same |
| `WithAuthenticationRefresh`: `EnableAutoRefresh` (default true), `RefreshBeforeExpiration` (default 5 min) | `enableAutoRefresh` (default true), `refreshBeforeExpiration` (default 5 min); the schedule is `max(L/2, min(0.8 L, L - refreshBeforeExpiration))` (OT-SES-258) | different (the L/2 floor stops a loop for a token shorter than the margin) |
| `RefreshAuthenticationAsync()` returns the new lifetime | `refreshAuthentication()`, answering the new `expiresIn` (section 4.5, informative) | same |
| events `AuthenticationRefreshed`, `AuthenticationRefreshFailed` | events `authenticationRefreshed`, `authenticationRefreshFailed` (section 4.5, informative) | same |
| proxies must forward `/refresh` | nothing to forward: the refresh rides the session the proxy already routes by its mount | dropped (no endpoint exists) |
| requires protocol version 1 or later | refresh is part of protocol 1 (OT-SES-257); there is no earlier protocol | same |
| (no counterpart) session state survives a refresh | the session's state (hub instances, group membership, client channels, record streams, caches) belongs to the session, not to its credential, so a refresh changes the principal and the expiry and nothing else (OT-SES-253) | added |
| (no counterpart) no bound on work a refresh does to a live stream | the re-judge of one stream is bounded by `rejudgeDeadline` (default 5 s, at most 30 s, OT-SES-259); the `PROBLEM` follows the handler's return, and on expiry the stream is reset `internal-error` and no `PROBLEM` follows | added |
| (no counterpart) no bound on validation of a refresh or the policy hook | the validation of one `REFRESH` and the refresh policy hook are bounded by `credentialValidationDeadline` (default 10 s, at most 30 s, OT-SES-261); on expiry or a throw the session closes `internal-error`, the result is discarded, the principal is unchanged, and no control `PROBLEM` is written; a judged refusal stays that step's `PROBLEM` (OT-SES-255) | added |
