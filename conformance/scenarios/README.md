<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# Session scenarios

Machine-readable exchanges between a client and a server that prove the rules of `spec/session.md` (`OT-SES-nnn`).
Every file follows `scenarios.schema.json` (JSON Schema 2020-12). A runner reads them; no language rewrites them.

| File | Holds |
| --- | --- |
| `session.catalog.json` | the neutral catalog every scenario runs against (a REST-only service `porch` with `roles: null` and one operation; a service `desk` with role `member` and eight hubs: `files` inheriting `member` with the file shapes (format `1.1`: `file-download` with `GET`, with `POST`, deny-all and anonymous behind a path token, `file-upload` of one file and of several, with and without a `request`, and `Archive` and `Fetch`, an upload and a download of up to 8 MiB, more than the per-stream cap of OT-SES-930), `items` inheriting `member` with every shape plus `Audit` overriding to `roles: ["admin"]`, `alerts` with role `admin` and a `push`, `boards` a record hub inheriting `member`, `entries` inheriting `member` with overlapping REST routes (`publish` and `latest` beside `{name}`, `publish/{part}` beside `{name}/detail`, a session-only `live` and `{name}/tags`, and a `push` `changed`), `local` inheriting `member` with a `unary`, a `server-stream` and a `client-stream` that list the session pair only, `lounge` with `roles: null` (anonymous, no `push`) holding `Feed` (a `server-stream`), `Hello` and `Talk` (a `duplex`) which inherit it and `Members` overriding to `roles: ["member"]`, `public` with explicit deny-all `roles: []` holding `Announce` (a `push`) and `Locked` which inherit deny-all, plus `Feed` (a `server-stream`), `Submit` and `Welcome` overriding with `roles: null`); checked with `tools/CatalogCheck file` |
| `session.json` | connect, protocol token, origin, credentials, hello, authentication, deadlines, drain, close |
| `refresh.json` | refreshing the credential in place: the session and its state stay, the refusals, expiry and grace |
| `transport-selection.json` | the WebSocket fallback (design lock D1, guard `fallback`) |
| `operations.json` | each shape's happy path, resolution, roles, validation, problems, cancellation, and a `uri` member (`items` operation `Link`: round trip without normalization, a relative reference, a space, a number, a null) |
| `framing.json` | every frame refusal of section 3 and the read deadlines |
| `hubs.json` | the client channel and `push`, and the calls of a hub operation that lists the session pair only (OT-CAT-061) |
| `record-hub.json` | the record hub (design lock D7, guard `open-update-delete`) |
| `rest.json` | the REST projection |
| `websocket.json` | the WebSocket binding: stream ids, `RESET` and its answer, text messages, and what each side delivers when the session ends (OT-SES-266) |
| `limits.json` | the limits of section 12 (and OT-WIRE-602) |
| `client.json` | what a generated client does with the address its application gives it: the cleartext rule of OT-SES-031 and the IPv6 zone-identifier rule of OT-SES-032 (OT-SES-030) |

## What a scenario is

A scenario is a list of steps by two peers, `client` and `server`, and by the `app`lication, the `clock` and the
`network`. Streams are numbered: 0 is the control stream and 1, 2, 3 the operation streams in the order the client opens
them (the WebSocket ids; on WebTransport the n-th bidirectional stream the client opens). Values are written in their
JSON wire form (`protocol.md` 4.4) under the catalog's type for that place; the runner writes and reads them in the
session codec, so one scenario runs with MessagePack and with JSON (`codecs` restricts it where bytes matter). Where a
refusal scenario puts a value of another kind in a place (a number where a uuid belongs, an object without a member),
the runner writes it token by token: an object of the catalog type as its members in position order, a JSON number as
the shortest integer, a string as a `str`, an array in a slot that is not a list (a value the codec will refuse) as an
`array` with the shortest header and its items token by token. Frames
written as `frameHex` are bytes; on the WebSocket the runner prefixes the stream id.

`start` saves the common opening: `connected` is an accepted CONNECT (or upgrade) with the token of the codec;
`ready` adds stream 0 with the client's `HELLO` `2.1` and `AUTHENTICATE` of the scenario's `principal` (`member` when
absent) and the server's `HELLO` `2.1` and `AUTHENTICATED` (`expiresIn` 3600000000 for the `anonymous` principal, OT-SES-226, and 300000000, 300 s, for every other principal).

On WebTransport, a terminal frame step is `end`, or `problem` from the server on an operation stream (not `problem` on
stream 0, the control stream, which is non-terminal and ends nothing by itself per OT-SES-251, and not a client-sent
`problem` such as `framing.json::problem-from-client`, OT-SES-330). When the runner writes a terminal frame step on
WebTransport, it writes the complete terminal frame in a single write with the stream FIN bit set on that write (so FIN
accompanies the final byte in the same QUIC `STREAM` frame rather than a separate trailing empty `STREAM` frame). When
the side under test sends a terminal frame step on WebTransport, the runner expects FIN on that direction and waits for
it before advancing to a subsequent step. A `frameHex` step writes bytes without FIN on WebTransport, and a `fin` step
is a FIN without a terminal frame. A `reset` step is `RESET_STREAM` and `STOP_SENDING` on WebTransport (both, unless a
direction already ended, OT-SES-500) and a `RESET` frame on the WebSocket; a `stopSending` step is `STOP_SENDING` on
WebTransport and a `RESET` after the actor's terminal frame on the WebSocket. On a WebTransport `reset` or
`stopSending` step, the runner fails if the actor emits `RESET_STREAM` or `STOP_SENDING` for a direction that already
ended with a protocol terminal frame and FIN, and strictly requires `RESET_STREAM` when the actor's send direction is
open and `STOP_SENDING` when the actor's QUIC receive stream is in `Recv` or `Size Known` (FIN and all preceding bytes
not yet received). When the actor's QUIC receive stream has already received FIN and all preceding bytes (`Data Recvd`
or `Data Read`, for example `fin-without-end-from-server`, `fin-without-end`, or `truncated-frame`) without a protocol
terminal frame, a wire `STOP_SENDING` is neither required nor forbidden: omitting it per RFC 9000 section 3.5 passes,
and if emitted it MUST carry the step's code (a mismatched code fails). In the combined case where the actor's send
direction already ended and its receive stream is in `Data Recvd` or `Data Read` without a terminal frame (such as
`fin-without-end-from-server`), the runner MUST NOT hang waiting for `STOP_SENDING`: it accepts zero wire reset frames
or a `STOP_SENDING` carrying the step's code, and fails if `RESET_STREAM` or a mismatched `STOP_SENDING` code is
emitted. A step with `transports`
runs only there. `reason` names the refusal behind a reset or a close; it is for the reader and is not on the wire.

A `sessionGone` step (WebTransport only) is `RESET_STREAM` and `STOP_SENDING` of that stream (including stream 0, the
control stream, for OT-SES-201) with the HTTP/3 error code `WT_SESSION_GONE` (0x170d7b68) while the runner leaves the
session open (OT-SES-201, OT-SES-266). The runner writes that raw code on the QUIC stream: a WebTransport API sends
mapped application codes only (draft-ietf-webtrans-http3-17 section 4.4).
`STOP_SENDING` is required or optional as for a `reset` step: it is neither required nor forbidden when the runner's QUIC
receive stream already holds FIN and all bytes before it (RFC 9000 section 3.5). A `clock` step runs only after the
`expect-session-gone-read` barrier that follows the step.

## How a runner executes them

A runner tests one implementation at a time and plays the other peer from the steps:

- **Server under test.** The runner opens the session and sends every `client` step. It expects every `server` step,
  in order within a stream (frames of different streams may interleave in any order), and nothing else on that stream
  until the scenario ends. It drives the server's application through the harness for the `app` steps of side
  `server`.
- **Client under test.** The runner accepts the session and sends every `server` step; it expects every `client`
  step and no other stream or frame from the client until the scenario ends, and drives the client's application through the harness for the `app` steps of side `client`.

A session scenario runs once on each transport it lists, except one whose unfiltered `connect` steps name both (the
fallback), which runs once. A scenario with `subject` runs only against that side. `clock` advances the implementation's time source (every
deadline of section 12 reads a clock the harness controls); `network` changes the path between the peers: `block-udp` drops every UDP datagram between the peers from that step on, so a WebTransport connection cannot be made and the WebSocket over TCP is unaffected. `silence-client` makes the client that the runner plays send nothing from that step on, no pong and no QUIC acknowledgement either, while the transport of the server still accepts what it writes unless `hold-writes` says otherwise.

### The harness

An implementation provides a harness that the runner calls. On the server side it serves `session.catalog.json` with
handlers that do what the `app` steps say, a maximum credential lifetime of one hour, a grace of five seconds, a
re-judge deadline of five seconds (the unset default of OT-SES-259), a credential-validation deadline of 10 seconds from the call of the validator, for
`AUTHENTICATE`, a `REFRESH` and a REST request (the unset default of OT-SES-227, OT-SES-261 and OT-SES-835), a terminal write deadline of five seconds (the unset default of OT-SES-944, which
OT-SES-824 uses on REST), no request timeout unless the scenario's `harness` sets `limits.rest.requestTimeoutMs` or `requestTimeoutMs` (OT-SES-825, OT-SES-826; `-1` is infinite and disables it), a handshake budget of 10 seconds for the arrival of `HELLO` and
`AUTHENTICATE` and for the transport taking the server's answering `HELLO` (OT-SES-222), a held-input deadline of 5 s (the unset default of `heldInputDeadline`, OT-SES-266), a drain deadline of
60 s from the `drain` call (OT-SES-230; longer than the 30 s post-authentication control-stream write bound of OT-SES-945, so a stalled
`DRAIN` write closes `overloaded` before the drain ends the session `going-away`), an idle timeout of 30 s and
a keep-alive interval of 10 s on WebTransport and the WebSocket (the unset defaults of OT-SES-021 and OT-SES-940), a no-progress timeout of 60 s for every file operation (the default of OT-SES-329, on the client side too), a minimum rate of 240 bytes in a second, over the last 20 s and judged after 5 s, for every upload, every started frame and every REST body (the defaults of OT-SES-336 and OT-SES-510), a
minimum rate of 240 bytes in a second, with at least 5 s for a part, for what a client takes (the defaults of OT-SES-947), a message write deadline of 60 s (OT-SES-946), a client stream limit of 64 MiB (OT-SES-355), and
it validates the tokens below, and it configures no optional per-call rate-limit check unless a step says `deny-rate-limit`, `throw-rate-limit` or `hold-rate-limit` (with the unset defaults `rateLimitTimeout` of 20 ms and `failureModeDeny` of `false`, unless the scenario's `harness` sets `rateLimitTimeoutMs` or `failureModeDeny`, OT-SES-317); on the client side it exposes the generated client of the same catalog with the default
refresh options and a handshake budget of 10 seconds (the unset default of `handshakeTimeout`, OT-SES-228). The client harness, when it controls its QUIC stack, uses the same idle-timeout bounds. An `option`
step builds that side with one option set and expects the construction refusal (`refused`) or the construction (`accepted`, the value at its bound); it does not open a session. With `transport` the
option is set as the override of that one transport (OT-SES-952). For `requestTimeout`, `operation` names one operation whose timeout is set; absent, the value is service-wide (OT-SES-825, OT-SES-826). An `option` step for `requestTimeout` is a construction check only and is not mixed with traffic steps; behaviour scenarios set the timeout in `harness` instead. `fileMessageLimitBytes` is the message limit, in bytes, that the server is built with for its `file-download` and `file-upload` operations (OT-SES-328). The harness offers no `onCredentialRefreshed` callback unless a step says `throw-on-refreshed`. The harness issues a token when a step uses it, from the clock of the scenario, so that its lifetime
is exact (the clock moves only on `clock` steps and in a step with `bytesPerSecond`):

| Token | Subject | Roles | `iat` | Lifetime (`exp` from issue) |
| --- | --- | --- | --- | --- |
| `member` | `s1` | `member` | issue | 300 s |
| `member-renewed` | `s1` | `member` | issue | 300 s |
| `member-promoted` | `s1` | `member`, `admin` | issue | 300 s |
| `member-demoted` | `s1` | none | issue | 300 s |
| `member-stale` | `s1` | `member` | issue | 60 s (earlier than the session's) |
| `member-old-iat` | `s1` | `member` | 10 s before the session's first token | 600 s |
| `member-expired` | `s1` | `member` | 310 s before issue | expired 10 s before issue |
| `member-expired-in-tolerance` | `s1` | `member` | 420 s before issue | expired 120 s before issue (inside a validator's usual 5-minute tolerance) |
| `member-zero-lifetime` | `s1` | `member` | issue | 0 s (`exp` is the moment of issue) |
| `member-no-expiry` | `s1` | `member` | issue | none (the server's cap applies) |
| `member-other-issuer` | `s1` from another trusted issuer | `member` | issue | 300 s |
| `member-8192-bytes` | `s1` | `member` | issue | 300 s; the token is exactly 8,192 bytes of ASCII (`b64token` characters), the longest OT-SES-111 and OT-SES-830 admit |
| `member-8193-bytes` | `s1` | `member` | issue | 300 s; the token is 8,193 bytes, one more than they admit: it is 401 `unauthenticated` |
| `admin` | `s2` | `member`, `admin` | issue | 300 s |
| `outsider` | `s3` | none | issue | 300 s |
| `refused` | | | | a token the server's validation refuses |
| `anonymous` | | | | no token: `AUTHENTICATE` carries null (OT-SES-226) |

The server's validator keeps its usual clock tolerance (five minutes); the expiry it uses is the token's own
(OT-SES-224), which `member-expired-in-tolerance` proves.

| `do` | Side | Meaning |
| --- | --- | --- |
| `return` | server | the handler of `operation` answers `value` (a unary or client-stream response) or the `values` in order (a stream) |
| `fail` | server | the handler raises `problem` (an application problem) |
| `fail-validation` | server | validation of `operation` refuses the request with `errors` |
| `throw` | server | the handler fails unexpectedly |
| `hold` | server | the handler of `operation` waits: until it is cancelled, or until a later `return` or `fail` step for it. With `values`, the handler of a server stream writes them first. A later `return` with neither `value` nor `values` ends the handler normally, and it writes nothing more |
| `expect-held` | server | a barrier: the runner goes on after the handler of `operation` that `hold` or `stall` holds has written its `values`, when it has any, and is waiting; for `hold-file`, the handler has given the descriptor, its `chunks` are written, the status has been sent and it is waiting |
| `stall` | server | the handler of `operation` accepts the stream, writes nothing (with `values`, the handler of a server stream writes them first and then nothing more), and does not return when it is cancelled, until that stream is reset, the response of that REST call is complete or aborted, or a later `return` or `fail` for it. The stall ends with that stream or response: the next call of the operation is not stalled. A demote of a stalled call cannot write its `PROBLEM` inside `rejudgeDeadline`, because the handler has not returned; the deadline abandons the stream with reset `internal-error` and no `PROBLEM` (OT-SES-259). A `PROBLEM` frame written while that handler is still outstanding fails the scenario. On REST a handler that still stalls when `terminalWriteDeadline` passes is abandoned: the call is answered 401 before the status and aborted after it (OT-SES-824), or 503 for OT-SES-825 |
| `throw-on-refreshed` | server | the server's `onCredentialRefreshed` callback throws when the next accepted refresh invokes it. The exception's text is not a wire value (OT-SES-260) |
| `push` | server | the hub sends the call `operation` with `value` to the session's client (`count` times when given); a `push` step that follows the client's `END` of that hub's client channel runs once the server has read that `END` (the runner waits for it: a call sent before that moment is not taken, OT-SES-613). This holds too while a held per-call rate-limit check still holds that channel's `OPEN`: the runner waits for the `END` to be read, but not for the channel to open, and the call is not taken (OT-SES-613) |
| `change-record` | server | another writer changes the record to `value` |
| `delete-record` | server | another writer deletes the record |
| `refuse-patch-in-band` | server | the record hub answers the next patch with `value` (a case of its response union) and keeps the stream |
| `drain`, `revoke` | server | the server drains the session; the token of the session, or of the running REST request, is revoked |
| `hold-authentication` | server | the server reads and judges `AUTHENTICATE` when it arrives, as always (the moment it accepts it), and withholds only the answer, `AUTHENTICATED` or the `PROBLEM` of OT-SES-221, until the scenario's server step that is that frame. No other step releases it: not the server's `HELLO`, not a `clock` step, not a stream the client opens (`stream-before-ready`), not a client `REFRESH` (`refresh-before-ready`). A scenario that ends, or whose session closes, while it is held never sends the answer. `anonymous-expiry-from-authenticated` relies on this: the clock moves between the accept and the send (OT-SES-226) |
| `expect-write-held` | server or client | a barrier: the runner goes on after the harness has seen the implementation start a write that the held transport did not take, or, after `stop-reading` on WebTransport, one that is not taken as OT-SES-945 defines it for that stream (on a session a frame on the wire, OT-SES-943 and OT-SES-945; on REST a write of the response body, OT-SES-824). When `stream` is given: on the WebSocket, which has one wire, that frame must belong to `stream` (a frame for another stream fails the scenario); on WebTransport, where streams are written independently, the runner goes on once a write on `stream` is held, and a held write on another stream does not fail the scenario. A step that follows it, a client `RESET` for example, is sent only then |
| `expect-write-queued` | server or client | a barrier: while `hold-writes` is active, the runner goes on after the implementation has queued a write behind the frame currently held on the wire. When `stream` is given, it waits for a frame of `stream` to be queued (OT-SES-945) |
| `expect-open-held` | server | a barrier: the runner goes on after the hub has read the record for the `OPEN` that `hold-open` holds |
| `expect-failure-text` | client | the text the client composes about the failure of `operation` (its message or string form) holds every string of `contains` and none of `excludes` (OT-SES-404) |
| `hold-writes`, `release-writes` | server or client | the transport of that side does not take the bytes the implementation under test writes (it does not accept them into a send buffer either), and takes them again on release. A write that is started stays in flight and the implementation is not told it failed. That is stronger than a peer that does not read: under the default send buffering of OT-SES-945, a peer that only stops reading still lets the local stack take the write into its buffer, so the 30 s bound of OT-SES-945 does not fire while the frame fits the send buffer. `hold-writes` refuses that local accept under the OT-SES-945 "taken" definition (including with send buffering on), distinct from `stop-reading`, so those scenarios bind (OT-SES-942 and OT-SES-943 on the WebSocket, and OT-SES-945 on the control stream on WebTransport). When `hold-writes` appears as the first step of a client scenario after `start: "connected"`, it takes effect before the client's first byte of `HELLO` (on WebTransport, the stream header of stream 0 passes and the hold starts at the first byte of the `HELLO` frame, and it holds the control stream and not the session close, OT-SES-228). On WebTransport it holds the control stream and the other session streams, and not the session close (the close capsule travels outside stream 0). On REST it is the bytes of a response body that are not taken; the status and the header fields of a response are taken as usual (OT-SES-824). A response with a held write is not complete under OT-SES-824 (the write has not returned). Nothing the side has already handed to the transport is taken back. The harness clock moves only on `clock` steps, and in a step with `bytesPerSecond`, so a held write is timed on the session clock |
| `buffer-writes` | server | on REST, the host accepts every body write and the completion of the response and returns at once while the client takes nothing, modelling a host that buffers without exposing whether the client took the bytes (OT-SES-824). It applies to the bytes written after the step: what the implementation wrote before it reaches the client, and the status and the header fields of a response are taken as usual |
| `release-one-frame` | server or client | on the WebSocket, while `hold-writes` is active, the transport takes the single frame currently started on the wire and stays held for the next frame (OT-SES-945) |
| `release-part` | server or client | while `hold-writes` is active, the transport completes the oldest outstanding write of a part (14,400 bytes, OT-SES-947) by taking all of its bytes, and takes nothing more; the runner goes on once the implementation has seen that part taken and a write of a later part is held (on WebTransport and REST that write may have started before, OT-SES-947). On the WebSocket the scenario fails when the write of a later part starts before the transport has taken this one. A ping or a pong that the implementation writes between two parts is taken as well, reaches the peer, and does not count as a part: the barrier goes on waiting for the next part. A scenario uses it only on a payload of at least three parts of the largest size. An implementation that writes the whole frame or body at once never passes it (OT-SES-329, OT-SES-943, OT-SES-946) |
| `hold-connect-writes` | server or client | on WebTransport, the transport of that side stops taking the bytes the implementation writes on the CONNECT stream (the close capsule) into any send buffer, leaving stream resets unaffected (OT-SES-240). `expect-open` observes no close capsule received by the peer while it is held, until the side resets the CONNECT stream |
| `withhold-connect-credit` | server or client | on WebTransport, the peer of that side withholds CONNECT-stream flow-control credit and does not acknowledge the close capsule, while the local send buffer of the side under test still accepts the capsule (default send buffering of OT-SES-945). Distinct from `hold-connect-writes`: the capsule is taken into the buffer, but OT-SES-240's 2 s bound still requires peer acknowledgement and the peer's end of CONNECT, so `expect-connect-reset` fires at 2 s and the session slot of OT-SES-005 is freed |
| `leave-connect-open` | server or client | on WebTransport, the peer of that side does not end its side of the CONNECT stream (no FIN and no reset): when the side under test sends the close capsule, the peer acknowledges it but leaves CONNECT open; when the peer itself sends the close capsule, it sends that capsule and likewise leaves CONNECT open. Distinct from `withhold-connect-credit`. Keep-alive from that peer does not hold the session slot past 2 s: OT-SES-240 then requires `STOP_SENDING` `WT_SESSION_GONE`, the slot is free, and if the connection holds no other session the server closes it |
| `set-buffered-amount` | server or client | on the WebSocket, the transport of that side is one that reports only how many bytes are still queued (the `bufferedAmount` of a browser `WebSocket`, OT-SES-932): it has taken every frame handed to it into its send queue, and `value` is that count in bytes before each hand-off, until a later `set-buffered-amount`. The next frame the implementation would hand to it is judged under OT-SES-932: while the count is not 0 and that count plus the frame would exceed half of the per-session byte budget the side waits, and a frame handed over in that time fails the scenario; once a later step lowers the count, the frame is handed over. When the count and the charges of the frames held pass the budget, the side closes `overloaded`. The runner goes on after each step once the implementation has read the new count. On that transport OT-SES-942, OT-SES-943 and the WebSocket control-frame ordering of OT-SES-945 do not apply |
| `delay-write-completion`, `release-write-completion` | server or client | the transport of that side delivers every byte the implementation hands to it and reports the completion of the write of `AUTHENTICATED` (on the server, OT-SES-223) or `AUTHENTICATE` (on the client, OT-SES-228) only when released; every other write completes as usual: the transport of a peer that reports completion late. As the first step of a client scenario after `start: "connected"`, it takes effect before the client's first byte |
| `stop-accepting`, `resume-accepting` | server | the protocol layer of the server resolves no `OPEN` until it does again: the streams pile up in the accept queue (OT-SES-930) |
| `delay-validation` | server | the credential validator answers `result` (`accept` or `refuse`) `delayMs` of the harness clock after it is called, for the next validation, an `AUTHENTICATE`, a `REFRESH` or a REST request. It returns, so it does not stall (OT-SES-227, OT-SES-261, OT-SES-835). A `revoke` or `clock` step that follows a REST request runs only once the validator has been called for it (OT-SES-824, OT-SES-835) |
| `hold-open`, `release-open` | server | the hub of the `boards` record hub reads the record, or learns it does not exist, when the next `OPEN` arrives, and withholds its answer until `release-open`; a `change-record` or `delete-record` in between is another writer's change while the hub is still opening (OT-SES-700) |
| `throw-token-provider` | client | the token provider of the application throws when the client asks it for the token of the next `count` automatic refreshes (1 when absent), and gives the token `principal` the time after (OT-SES-263) |
| `throw-initial-token-provider` | client | the token provider of the application throws for the first token of the handshake. As the first step after `start: "connected"` it is in place before the client connects. A client that asks for the token before it connects opens no session, and only its report is checked: its `close` step is then met. If the client connects first, the runner accepts its `HELLO` and, after the `expect-handshake-failed` step, requires the client's close `internal-error` without a `clock` step (OT-SES-228) |
| `null-initial-token-provider` | client | the token provider of the application returns null for the first token of the handshake. As the first step after `start: "connected"` it is in place before the client connects. It is not a failure: the client's `AUTHENTICATE` carries null (the token `anonymous`; OT-SES-226, OT-SES-228) |
| `empty-initial-token-provider` | client | the token provider of the application returns the empty string for the first token of the handshake. As the first step after `start: "connected"` it is in place before the client connects. It is not "no token" and not a usable token, so it is a provider failure: if the client connects first, the runner accepts its `HELLO` and, after the `expect-handshake-failed` step, requires the client's close `internal-error` without a `clock` step (OT-SES-228) |
| `hold-token-provider` | client | the token provider of the application does not answer the next request. As the first step after `start: "connected"` it is in place before the client connects. The provider answers at once, with the token `member`, a request made before the client's transport reported the session established, and does not answer the next request made after it. The runner accepts the client's `HELLO` and `AUTHENTICATE` before the close and requires neither. The first `clock` step runs only once the held request has been made or the client's `AUTHENTICATE` has arrived (OT-SES-228) |
| `expect-session-closed` | server or client | that side reported the session closed with `close` (OT-SES-264, OT-SES-266, OT-SES-945) |
| `return-without-ending` | server | the handler of `operation` writes `values` (none when absent), then returns normally with no terminal frame: the server ends the call itself (OT-SES-334) |
| `drain-host` | server | the host stops taking sessions, as a drain does (OT-SES-005, OT-SES-230); sessions it holds are drained as `drain` does, and REST requests are refused 503 `unavailable` (`detail` null, OT-SES-803 step 8) |
| `open-session` | client | the application gives the generated client the `address`; `expect` `refused` means the client opens no connection, looks up no name and reports the refusal to its application naming the class of the host or fault, never the host (OT-SES-031, OT-SES-032), and `opened` means it opens a connection. The runner counts connections and name lookups of the client under test. The runner gives the client a connection factory and a resolver that record each request and reach no network, and resolves `server.test` to itself. With `redirectTo`, the server named by `address` answers the request of the client with a 307 whose `Location` is `redirectTo`: the client opens no connection to the target and reports the refusal (`expect` `refused`), and a request to the target fails the scenario (OT-SES-031). With `proxy`, the process of the client has that environment proxy: for a cleartext connection to a loopback host the runner fails the scenario if the client asks the proxy for it, and the connection is opened (`expect` `opened`). `OT_BASE_ADDRESS` is the name the runners of the language repositories use to give a client the address of a server (OT-SES-030) |
| `refuse-refresh` | server | the server's refresh policy refuses the next `REFRESH` |
| `deny-rate-limit` | server | the server's optional per-call rate-limit check (OT-SES-317) denies the next call that reaches it (429 `too-many-calls`, `detail` null); that one call only |
| `throw-rate-limit` | server | the server's optional per-call rate-limit check (OT-SES-317) throws for the next call that reaches it (lets the call through when `failureModeDeny` is `false`, the default; 500 `internal-error`, `detail` null, exception text not on the wire when `failureModeDeny` is `true`); that one call only |
| `hold-rate-limit`, `release-rate-limit` | server | the server's optional per-call rate-limit check (OT-SES-317) yields (it does not block the thread, P97) and waits until `release-rate-limit` gives its `outcome` (`allow`, `deny` or `throw`), or the scenario ends, and does not return on cancellation; that one call only. On `release-rate-limit`, the runner goes on only once the check has returned and the server has done all work that its result made due, which is none for a result it discards |
| `expect-rate-limit-held` | server | a barrier: the runner goes on after the held per-call rate-limit check has been entered and is waiting (OT-SES-317) |
| `expect-rate-limit-cancelled` | server | a barrier: the runner goes on after the held per-call rate-limit check has observed its cancellation signal (without returning, OT-SES-317) |
| `expect-rate-limit-not-cancelled` | server | the server has done all work that the previous step made due, and the held per-call rate-limit check has observed no cancellation (OT-SES-317) |
| `stall-validation` | server | the server's credential validator does not return for the next validation, the next `AUTHENTICATE`, the next `REFRESH` or the next REST request that reaches it, and does not observe cancellation, until the session closes or the REST request ends. A `revoke` or `clock` step that follows a REST request runs only once the validator has been called for it (OT-SES-824, OT-SES-835). Completing it after the close or after the REST 500 does not set or replace the principal, does not invoke the handler, and does not write `AUTHENTICATED` or `REFRESHED` (OT-SES-227, OT-SES-261, OT-SES-835): that is an obligation of the harness, since no scenario step releases the stalled validator, and the runner can observe only that nothing follows. The stall is that one validation only |
| `throw-validation` | server | the server's credential validator throws for the next validation, the next `AUTHENTICATE`, the next `REFRESH` or the next REST request that reaches it. The exception's text is not a wire value (OT-SES-227, OT-SES-261, OT-SES-835). That validation only |
| `expect-validation-cancelled` | server | the server requested cancellation of the credential validator for the request (OT-SES-835) |
| `refresh` | client | the application asks for a refresh now (`refreshAuthentication()`), with the token `principal` |
| `expect-refreshed` | client | the client reported a refresh with the lifetime `expiresIn` (microseconds) |
| `expect-refresh-failed` | client | the client reported a failed refresh: with `problem` (a refusal of the server, the session still open), with `reason` `token-provider-failed` (OT-SES-263: the token provider failed, nothing is on the wire, the session still open; a client that reports it through the local problem of OT-SES-412 shows the code of that problem as the reason; for `connection-lost` the form is `close` `going-away`), or with `close` (the session is closed: `going-away` under OT-SES-264, or `overloaded` under OT-SES-945, with no local problem on that automatic-refresh report) |
| `expect-handshake-failed` | client | the client reported that the handshake failed, without waiting for the peer to answer the close or for its own close to be taken, with `problem` (a refusing `PROBLEM`, OT-SES-221), `reason` (`token-provider-failed`, OT-SES-228) or `close` (the session close code, OT-SES-228). `token-provider-failed` is the scenario's name for the provider's failure (its exception or an empty string); it is not the local problem of OT-SES-412, which is for an automatic refresh only. With `problem`, a report made at any moment after the client read that `PROBLEM` satisfies the step. The runner does not answer the client's close, and does not end the connection, before this step has passed |
| `hold-results`, `release-results` | client | the application takes no result, item or failure of `operation` until released, while the client goes on reading the transport (on the WebSocket until a full file stream pauses it, OT-SES-931). The scenarios release after `expect-session-closed`, so that the session was reported before any item was taken (OT-SES-266) |
| `take-chunk` | client | the application takes the whole of the oldest chunk that the client holds of the download of `operation`, and nothing more, while `hold-results` holds the rest; the runner goes on once it has been taken (OT-SES-329) |
| `hold-input`, `release-input` | server | the handler of `operation` runs, writes nothing and takes no message of its request stream until released, while the server goes on reading the transport (on the WebSocket until a full file stream pauses it, OT-SES-931); it observes its cancellation while held |
| `expect-input-held` | server | a barrier: the runner goes on after the handler that `hold-input` holds is running and waiting |
| `expect-input` | server | the released handler received exactly `values` from its request stream, in order, and the stream then failed: it did not complete normally (OT-SES-266). For a `file-upload`, `files` in place of `values`: each file the handler received, with the bytes it received |
| `expect-input-completed` | server | as `expect-input`, except that the stream completed normally: its `END` had been read |
| `stop-reading`, `resume-reading` | client, or the runner as server on WebTransport | the client (the runner, or the implementation under test) stops reading, and reads again. A runner that is the server gives the operation streams that the client opens no flow-control credit in the same way, and stream 0 its usual credit. On WebTransport a stalled reader gives the client channel no flow-control credit (an initial stream data limit of 0 for the streams it opens, and no `MAX_STREAM_DATA` until it resumes), so every call the server sends stays queued (OT-SES-613). A side under test whose QUIC stack has a send-buffering setting runs these steps with it off (OT-SES-945), unless the scenario's `harness.sendBuffering` is `true` (then send buffering stays on) |
| `expect-write-fails` | server | the session of the handler of `operation` has ended. A released handler does not return when its request stream ends or fails: it catches the failure and stays running until this step, then writes `value` to its response stream. The write must complete with an error; a write that succeeds or never completes fails the scenario (OT-SES-266) |
| `expect-session-gone-read` | client | a barrier: the runner goes on after the harness has seen the implementation read the `WT_SESSION_GONE` reset of a `sessionGone` step |
| `expect-pending` | client | the call of `operation` has not ended |
| `expect-cancelled` | server | the handler of `operation` observed the cancellation |
| `expect-not-cancelled` | server | the handler of the live call of `operation` has observed no cancellation, up to this step |
| `expect-returned` | server | the handler of the live call of `operation` that the re-judge just cancelled has returned. The runner reaches this step before it accepts a later frame on that stream. A `PROBLEM` written before the return fails the scenario: the re-judge `PROBLEM` follows the return and is never written while the handler still owns the stream (OT-SES-259). A call already reset was abandoned, and does not satisfy this step |
| `expect-not-called` | server | the handler of `operation` never ran, up to this step. After `resume-accepting` the runner reaches this step only once the server has resolved or dropped every `OPEN` that was queued |
| `call` | client | the application calls `operation` with `parameters` and `request` (or `requests`, a client stream) |
| `cancel` | client | the application cancels its call, or its deadline of `deadlineMs` passes |
| `expect-result` | client | the call returned `value` (or the stream yielded `values`) |
| `expect-error` | client | the call failed with `problem`, a `reset` code (the error/reset code observed by the client application, whether or not a wire reset was sent, OT-SES-342) or a session `close`, or with `reason`: a failure the client reports itself (OT-SES-343) |
| `expect-messages`, `expect-pushes` | client | the application received `values` (a stream, a record) or the pushes |
| `return-file` | server | the handler of `operation` answers a `file-download` with `file`: its descriptor, then one write for each of `chunks` (base64), then it returns |
| `hold-file` | server | the handler gives the descriptor and the `chunks` of `file` and then waits, as `hold` does; a later `return` step, with no `value` or `values`, ends the handler normally |
| `write-chunk` | server | the handler that `hold-file` holds offers one more `chunk` (base64) and waits again; a runtime that takes no further chunk before the transport took the earlier ones leaves it waiting |
| `expect-reading-paused` | server or client | a barrier, on the WebSocket: the runner goes on after the harness has seen the implementation read everything before the frame that does not fit the buffer of `stream`, and as much of its payload as fits, and stop reading (OT-SES-931) |
| `expect-payload-read` | server or client | a barrier, on the WebSocket: the runner goes on after the implementation has read, in all, at least `bytes` bytes of the payload that did not fit the buffer of `stream`, while the rest still waits. An implementation that waits until the rest fits never passes it (OT-SES-931) |
| `expect-source-not-read` | client | the client has taken no byte from the source of the files of the `call` of `operation`, up to this step (OT-SES-932) |
| `expect-source-open` | client | the client has not closed the source of any file of the `call` of `operation`: the application can still use each (OT-SES-335) |
| `expect-awaiting-file` | server | a barrier: the runner goes on after the server has read everything that the client sent of the upload to `operation`, and the handler has taken what it could take and waits for the next bytes (OT-SES-336) |
| `expect-files` | server | the handler of `operation` received `request` (when the operation has one) and `files`, each with its whole content in `data` (base64) |
| `expect-file` | client | the download call yielded `file` |

`expect-messages` of a record stream accepts the first message, the last message and any of the states between (OT-SES-701 lets a record skip a state).

Unless a step of the server drives it, the `upload` handler of the server harness takes the messages that the application layer collected (OT-SES-353) and answers their count at the client's `END`; that collection is what OT-SES-353 charges to the byte budget. `expect-error` with a `reason` and no `problem`, `reset` or `close` is a failure the client reports itself, not one it read from the server (OT-SES-343). A REST download that the client refuses (OT-SES-327) has no wire code: its `expect-error` names only the `operation`. A client runner fails a scenario on an app report that no step expects (a refresh, a failed refresh, a failed handshake, a session closed, an error), as it fails on a frame that no step expects, except the report of the session closed, and the failure of a call or of a refresh that this close ends, after a `close` step of the scenario: those are checked only where an `expect-session-closed`, `expect-refresh-failed` or `expect-error` step names them. In a scenario whose steps end the handshake before the client is ready (a refused connect, a close, or an `expect-handshake-failed` step), the reports of the failed handshake and of the session closed are checked only where an `expect-handshake-failed` or `expect-session-closed` step names them; in every other scenario a report of a failed handshake fails it.

The `boards` record hub of the server harness holds one record per id. `Open` with a `RecordOpen` whose `id` is set answers
the record `change-record` last set for that id (404 `record-not-found` when there is none); with a null `id` it creates
the record `{ "$type": "board", "id": "7c3e2b1a-0d4f-4a5b-9c8d-e7f6a5b4c3d2", "title": "", "votes": 0 }` and answers it, applies each `boardPatch` to it (a null member is not
changed) and answers the whole record, and on `boardDelete` deletes it and answers `boardDeleted` and `END`.
`change-record` and `delete-record` while a stream is open are another writer's change.

A frame step with `count` stands for that many steps: the same frame (an `open`, a `message`, an `end`, a `problem`,
...) on the streams `stream`, `stream + 1`, and so on, and on the one stream for a `push`. A `reset` step with `count` stands for that many resets on the streams
`stream`, `stream + 1`, and so on. A `call` step with `count` starts that many calls one after another, without waiting for any to end, each on the next stream, and an `expect-error` step with `count` expects that many failed calls, in the order the calls started.

A `head` of a file shape is a `message` that holds a `FileHead` (OT-SES-113) in its JSON wire form; it is a protocol
type, not a catalog type. A `data` frame holds the raw bytes of a chunk (OT-SES-114), written here as base64 and never so
on the wire. A `call` of a `file-upload` gives the client `files`; `contentLength` there is the length that the byte
source reports, null for a source that knows none (OT-SES-335). Each file's `data` is passed as a byte source that the client reads after writing its `head` and splits into non-empty chunks itself, so `empty-data` applies only to a client API that lets an application supply raw chunks directly and has no client `call` scenario (server refusal of an empty chunk is covered by the server scenarios). The `file-upload` handlers of the server harness read every
file unless a step says otherwise; a `fail` step before the `open` makes the handler fail before it reads one. A `body` of `hex` is the raw bytes of a body: a downloaded file, a raw upload or a body that `parts` cannot express. A `body` of `runs` is raw bytes too: the `hex` of each run, `count` times, one run after another.

A `body` of `parts` is a `multipart/form-data` body (OT-SES-816). The step writes its `content-type` without the
parameter, and the runner adds a `boundary` of its own choice, writes each part in order as that rule says, and ends with
the close delimiter; no part at all is the close delimiter alone. A `request` part is one `value` in the codec of its
`contentType`. When the client is under test, the runner reads the body with the client's `boundary` and compares the parts, and the bytes between the quotation marks of each `name` and `filename` are those that the rule writes; `fileNameHex` states those of `filename`. A step with `unknownLength` states no `Content-Length` (the chunked transfer coding on HTTP/1.1).

An `http` step with `unfinished` sends its headers and the parts, the frames or the bytes of its body and does not end the body (`parts` without the close delimiter): the connection
stays open and nothing more is sent.

A `data` frame with `split` is met by two or more consecutive `DATA` of the side under test, none of them empty, that
together hold exactly its bytes and are each charged, payload plus 64 bytes, no more than half of `sessionBufferBytes`
(OT-SES-335). Without `split`, one step is one frame.

An object `{ "$repeat": "a", "count": 300000 }` in a `value`, a `values`, the `chunks` of a file, a `chunk` or the `data` of a `data` frame stands for
that string repeated so many times. It is a notation of the scenarios and never on the wire.

A frame step or an `http` step with `bytesPerSecond` is written slowly: the runner writes that many bytes, moves the clock
by 1 s, and goes on until the frame or the body is whole. On the WebSocket it is one message without fragments, so no
ping or pong of the runner can pass before its end, and the runner answers the pings after it.

When a server resets a stream on WebTransport because a part was taken too late (OT-SES-947), the reset can overtake the
bytes of the frame before it. The runner does not judge what arrived of that frame there; on the WebSocket the whole
frame comes before the `RESET`, and the scenario lists it. In the same way it does not judge which bytes of a REST
response came before an abort whose step lists no `body`.

After each `clock` step of a session scenario the runner waits until the implementation has done all work that the step
made due, before it starts the next step. A frame, a `reset` or a `stopSending` of the side under test that a step lists after a
`clock` step fails the scenario when it arrives before the runner has started the last `clock` step that precedes it, so a deadline that fires too early is seen, also where a barrier such as `expect-open` shows only that the
session is open.

The client that the runner plays stays alive during `clock` steps, also in one long step: it answers each ping that reaches it with
a pong, on WebTransport it acknowledges QUIC packets, and the runner lets it do so before a silence or idle limit of
the server passes: it advances the clock of a long step in pieces, none longer than the time to the next ping of either side. It sends no ping and no unsolicited pong of its own; a `keep-alive` step does. A ping that waits behind a
frame that `hold-writes` holds does not reach it, so it answers none. After a `silence-client` step it answers nothing.

The server that the runner plays, for a client under test, does the same and also sends the keep-alives of a server during `clock`
steps, at the default intervals: a WebSocket ping and a QUIC PING every 10 s. A scenario with a `keep-alive` step of
the server is excepted: there those steps are the only keep-alives that the server sends, as in `ws-own-stalled-write-close-delivers-nothing`
and `ws-client-stalled-refresh-write-ends-the-session`, where it falls silent after one.

A `keep-alive` step with `peerIdleTimeout` is played only where the harness says that its QUIC stack exposes the idle
timeout of the peer (`exposed`) or does not (`hidden`); the scenario runs, and is reported, in both cases (OT-SES-021).

A `keep-alive` step of a client on the WebSocket whose reading is paused is met by a ping or by an unsolicited pong
(OT-SES-931).

An `httpResponse` step is the end of a response, complete or aborted. A runner fails a scenario whose response ends
before the runner has started the last step that precedes its `httpResponse` step. After each `app` or `clock` step that
follows the request, except that last one, the runner waits until the implementation has done all work that the step made
due, and checks that the response has not ended, before it starts the next step. After a `drop-connection` step the runner no longer
checks the response, and the scenario has no `httpResponse` step; the runner still waits after each step until the
implementation has done all work that the step made due.

Response headers a step lists must be present with exactly those values; other headers are not judged, except that
a response must carry none of the headers its step names in `absentHeaders` (lowercase names, matched without regard to
case). When a server
answers a refused `OPEN` with a `PROBLEM` before it has read the client's `END`, it then sends `STOP_SENDING` with
`cancel` (OT-SES-332; on the WebSocket a `RESET` with `cancel`): a runner accepts that after a terminal `PROBLEM` even
where the scenario does not list it. By contrast, a runner refuses (fails on) a client `RESET` (or, on WebTransport,
`RESET_STREAM` or `STOP_SENDING`) for a stream that is already over where the scenario lists none: under OT-SES-333, a
stream is already over only when both directions have ended with a well-framed terminal frame passing OT-SES-106 through
its full payload bytes (and, on WebTransport, both FINs: the client's handed to the transport and the server's already
received alongside or with the frame; not a FIN without a terminal frame, OT-SES-331), and when refusing a frame or
value on such a stream the client MUST NOT write a reset (OT-SES-342). Similarly, on a half-open WebTransport `reset` or `stopSending` step, the runner fails if the client emits
`RESET_STREAM` or `STOP_SENDING` for a direction that already ended (whereas when the QUIC receive stream is in
`Data Recvd` or `Data Read` without a protocol terminal frame, wire `STOP_SENDING` is neither required nor forbidden
per RFC 9000 section 3.5 as stated above and MUST carry the step's code if emitted; in the combined case where the send
direction already ended and the receive stream is in `Data Recvd` or `Data Read` without a terminal frame, such as
`fin-without-end-from-server`, the runner MUST NOT hang waiting for `STOP_SENDING`, accepting zero wire reset frames or
a `STOP_SENDING` carrying the step's code and failing on `RESET_STREAM` or a mismatched `STOP_SENDING` code). Before
ending a client scenario that expects no reset on an already-over stream, or a half-open WebTransport `reset` or
`stopSending` client scenario (such as `wt-client-resets-half-open-record-on-refused-problem` or the client-ended
`stopSending` scenarios), the runner MUST drain pending inbound transport frames and confirm stream closure without
`RESET`, `RESET_STREAM`, or `STOP_SENDING` on the already-over stream or the already-ended direction. On the WebSocket,
a follow-up call on stream 2 fences ordered delivery without sleeping; on WebTransport, streams are unordered
(OT-SES-350), so stream 2 confirms the session stays usable while the runner separately waits for and verifies stream
1's own clean closure for each already-ended direction (receive side ended cleanly with no `RESET_STREAM`; send side
acknowledged with no `STOP_SENDING`) and drains pending stream-1 events so an unordered stream-2 completion cannot miss
a late forbidden `RESET_STREAM` or `STOP_SENDING` on stream 1. On the receiving side on the WebSocket (server or client), a
peer under test still drops a late `RESET` for an already-over stream (for example
`ws-reset-after-the-end-of-the-call-is-dropped`, OT-SES-922), because, for example, a client `cancel` or an earlier
reset can race the end of a call on the wire.

A problem in a step lists `status` and `title`; `type` defaults to `https://opentransport.dev/problems/<title>`,
`detail` to null and `errors` to empty. `expiresIn` of `authenticated` and `refreshed` is in microseconds; absent
means any positive lifetime. A `refresh` frame with `replay` sends the exact token of the previous `refresh` again.

A scenario with a `harness` builds the side under test with the limits it names, each set as OT-SES-005, OT-SES-317 and section 12 allow: `maxSessions` is the session cap of OT-SES-005, `sessionBufferBytes` the per-session byte budget of OT-SES-930, and `handshakeTimeoutMs` the client's `handshakeTimeout` in milliseconds (OT-SES-228), `rateLimitTimeoutMs` is `rateLimitTimeout` in milliseconds (0 disables the timeout) and `failureModeDeny` sets OT-SES-317 fail-closed mode when `true`, `idleTimeoutMs` is the server's `idleTimeout` in milliseconds, on both session transports (OT-SES-021, OT-SES-940), which an `option` step of the same scenario is judged against, as it is against `keepAliveIntervalMs`, `fileNoProgressTimeoutMs` holds the no-progress timeout of OT-SES-329 in milliseconds for each operation it names by its key (the others keep 60 s), `fileLimits` holds the lowered file limits of OT-SES-325 in the same way, `keepAliveIntervalMs` is the server's `keepAliveInterval` in milliseconds (OT-SES-021), `messageWriteDeadlineMs` holds the `messageWriteDeadline` of OT-SES-946 in milliseconds for each operation it names, on a session and on REST (the others keep 60 s), `minimumUploadRate` holds the minimum rate of OT-SES-336 as `bytesPerSecond` and the time after which it is judged as `afterMs`, in the same way (the others keep the defaults), `minimumResponseRate` holds the minimum rate of OT-SES-947 as `bytesPerSecond` and the least time of a part as `afterMs`, in the same way, `clientStreamLimit` holds the limit of OT-SES-355 in bytes for each operation it names, `requestTimeoutMs` holds the `requestTimeout` of OT-SES-825 in milliseconds for each operation it names (`-1` disables it; OT-SES-826), `limits` holds shared values of `openTransportLimits` in milliseconds and, in `webTransport`, `webSocket` and `rest`, the overrides of one transport (OT-SES-952), against which the values for an operation go first (`limits.rest.requestTimeoutMs` is the service-wide REST request timeout), `peerIdleTimeoutMs` is the QUIC idle timeout (`max_idle_timeout`) that the peer played by the runner advertises, in milliseconds (OT-SES-021), `fileSendBuffering` lists the keys of the file operations whose per-endpoint override turns send buffering on (OT-SES-945; it is off for the others, whatever `sendBuffering` says), `sendBuffering` is the default QUIC send-buffering setting of the side under test (OT-SES-945; when `true`, `stop-reading` and `withhold-connect-credit` keep buffering on). A step with `session` 2 is the CONNECT of a second connection and its answer (after a close of session 1, the runner sends it once the transport of session 1 has ended); a refused connect opens no session. A `network` step with `expect-ended` is the observation that the connection of the transport has ended by that step: on the WebSocket, with no close frame from the side under test (OT-SES-942, OT-SES-943); on WebTransport, that the connection is ended (a close capsule may already have been received). An end earlier than the step is accepted, as those bounds are only the latest moment. A `network` step with `expect-open` is the observation that the transport is still open: on the WebSocket, that the connection is open; on WebTransport, that no close capsule has been received by the peer, the CONNECT stream is open and the connection is open. `expect-connect-reset` is the observation that by that step the side under test has ended the WebTransport CONNECT for OT-SES-240's 2 s bound: it has reset its sending direction if that had not completed, and has sent `STOP_SENDING` with `WT_SESSION_GONE` if the peer's direction was still open (a reset alone is not enough once all data and the FIN are acknowledged); an earlier end is accepted, as the 2 s bound is only the latest moment. The end of the connection, closed by the side under test, also satisfies `expect-connect-reset` (a peer may see only `CONNECTION_CLOSE` if the reset or `STOP_SENDING` is lost or discarded when the connection closes, RFC 9000 section 10.2). At that moment the session slot of OT-SES-005 is free; if the connection holds no other session the server closes it. `expect-closed-without-code` is that the side under test sent a WebSocket close frame with no status code and no reason and the connection then ended (OT-SES-940). `expect-closed-with-fin` is, on the WebSocket, that the peer has received the whole close frame that the `close` step before it names, and that the TCP connection then ended with a FIN and not with a RST (OT-SES-931): the runner answers the close frame with its own (OT-SES-942) and reads until the connection ends, and a connection reset, or an end without that close frame, fails the step. The server that the runner plays sends the close of a `network` step with `close-without-reason`: the WebTransport application error code 0 and an empty reason (as a close capsule, the form that the `close()` of the W3C API writes; a clean end of the CONNECT stream without a capsule is the same close, and a runner may run both), or the WebSocket close code 1000 and an empty reason (OT-SES-242); with `close-with-wrong-reason`: the code `going-away` (5, 4005) and the reason `done`, which is not the name of that code; and with `close-with-unknown-code`: a code that the table does not hold (10, 4010) with a reason. A client answers a WebSocket close frame with its own (OT-SES-942), so the scenarios that follow these steps do not observe the end of the connection. For a client under test, a `clock` step after the server's `AUTHENTICATED` (or in the `ready` start) runs only once the client has read the frame and reported the session ready, so that the lifetime it read counts from the moment of the step. For a client under test, a `clock` step after the server's `HELLO`, or after a `PROBLEM` on the control stream during the handshake, runs only once the client has read that frame, so that the remaining budget of OT-SES-228 is observed after the frame was read. While `hold-writes` holds the client's writes, the runner does not wait for that read: `expect-write-held` is the barrier. A `network` step with `lose-control-stream` is a failure of the transport of the client under test that kills its control stream without a reset or a FIN from the server (on WebSocket the TCP connection ends with no close frame), and `fail-writes` makes every write of that client fail from then on (OT-SES-264). With `drop-connection` the peer that the runner plays ends the connection with no close frame and no session close code, after everything it wrote before the step, so that the side under test reads all of it and then loses the connection (OT-SES-266). On REST, `drop-connection` drops the connection once the validator has been called for the request, and the runner goes on once the server has seen the loss (OT-SES-835). On the WebSocket the runner first reads everything the side under test sent, and then ends the TCP connection with a FIN and never a RST. A `fragmentHex` step is the first fragment of a binary WebSocket message, written with FIN clear and never finished. The `stall` and `stall-validation` steps are a handler and a validator that do not return and do not observe cancellation: they yield (an await that never completes), they do not block the thread, so that a runtime that cannot preempt meets the scenarios of OT-SES-227, OT-SES-259, OT-SES-261 and OT-SES-835 as every other runtime does (point P97). A request header written as an array is one header field line for each string of the array.

## Rules without a scenario

Every `OT-SES` rule is cited by a scenario except these, each for a stated reason: OT-SES-004 (the WebTransport draft is
negotiated below this protocol; `spec/draft-matrix.md` and the scenarios of the WebTransport layer cover it);
OT-SES-112 (the depth accounting of protocol objects is pinned by
`vectors/session.json` and by `protocol.md` section 4 vectors, not by an exchange); OT-SES-970 (what a server writes to its
logs is not on the wire); OT-SES-231, OT-SES-351, OT-SES-352 and OT-SES-601 (what an application or a server does with no frame to show it);
OT-SES-242, the closes that a transport writes with no code of its own: a QUIC close without a session close and a WebSocket close frame with no status code (the observations of `refresh.json` and `websocket.json`; no `network` step writes them).

## Guards of the design lock

`transport-selection.json::fallback` (D1) and `record-hub.json::open-update-delete` (D7) are the guard scenarios the
lock names.

## Checking

The files are checked against `scenarios.schema.json` and the catalog with `tools/CatalogCheck file
conformance/scenarios/session.catalog.json`. A runner is not part of this repository yet; each language's runner is
its repository's task, and each must report every scenario as passed or failed, never skipped, with an AOT column
(`AGENTS.md` rule 10). No scenario is limited to one language runtime. `refresh.json::refresh-demote-deadline-expires`
and `refresh.json::refresh-hook-throw-closes` run on both runtimes, on both transports and both codecs. The deadline
scenario advances the harness clock by 4999 ms, at which the stalled stream has no reset and no `PROBLEM`, and then
by 1 ms, at which the server resets it `internal-error` and writes no `PROBLEM`: the handler has not returned, so a
`PROBLEM` before that reset fails. A later call whose handler returns when cancelled is then demoted, and the
`PROBLEM` 403 is expected only after `expect-returned`, never before it.
`record-hub.json::record-open-refusal-the-peer-never-reads-resets-internal-error` runs the same way: at 4,999 ms stream 1
has no reset and no frame (a `PROBLEM` or an earlier reset fails), and at 5,000 ms the server resets it `internal-error`.
`refresh.json::refresh-validation-deadline-expires` and `refresh.json::refresh-validation-refusal-keeps-session`
run the same way. The validation-deadline scenario advances the harness clock by 9999 ms, at which the session has
no close and no control `PROBLEM`, and then by 1 ms, at which the server closes `internal-error` with the code name
only: a `PROBLEM` or a `REFRESHED` before that close fails, and completing the stalled validator after the close must
not replace the principal.
`session.json::handshake-validation-deadline-expires`, `session.json::handshake-validation-deadline-counts-from-the-validator`
and `session.json::handshake-validation-throw-closes` run the same way for `AUTHENTICATE`. The first advances the
harness clock by 9999 ms, at which the session has no close, and then by 1 ms, at which the server closes
`internal-error`: a `PROBLEM`, an `AUTHENTICATED` or a `handshake-timeout` fails, and completing the stalled validator
after the close must not set the principal. The second sends `AUTHENTICATE` after 4000 ms and expects the same close
10 s after the server called the validator, at 14 000 ms in all. The third expects the close at once, with no `PROBLEM`. A refused
token is `session.json::authenticate-refused`: the `PROBLEM` 401 and then `unauthenticated`.
`session.json::client-handshake-timeout-no-hello`, `session.json::client-handshake-timeout-no-authenticated`,
`session.json::client-handshake-timeout-write-blocked-webtransport`,
`session.json::client-handshake-timeout-write-blocked-websocket`,
`session.json::client-handshake-timeout-no-close-after-problem`,
`session.json::client-handshake-timeout-token-provider-stalled` and `session.json::client-handshake-timeout-configured`
run the same way for the client's `handshakeTimeout` (OT-SES-228): before the final 1 ms `clock` step, the client has
neither closed the session nor reported `handshake-timeout`, and the connection is open; once that 1 ms has elapsed,
the client reports the failure and closes (or ends the WebSocket connection within 2 s per OT-SES-942 when a write is
held).

`operations.json::rate-limit-timeout-allows-by-default` and `operations.json::rate-limit-timeout-denies-500-when-failure-mode-deny`
run the same way for `rateLimitTimeout` (OT-SES-317): both advance the harness clock by 19 ms, at which no frame has
been written and the handler has not been called, and then by 1 ms, at which the default mode lets the call through to
the handler and `failureModeDeny` answers `PROBLEM` 500 `internal-error` (`detail` null); a subsequent
`release-rate-limit` proves that the late result is discarded.
