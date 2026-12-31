# Session and RPC protocol: decisions, evidence, alternatives (work package P1)

Status: design note for `spec/session.md`. Every decision below is written as normative text there, with a rule id
`OT-SES-nnn`, and is tested by a scenario in `conformance/scenarios/`. Points that need the owner are in
`docs/design/s0-open-points.md` (P56 to P80), each with the default this specification adopts.

## The problem

The repository fixes the wire form of every value (`spec/protocol.md` section 4) and the catalog that names every
operation (`spec/catalog.md`), and the QUIC and WebTransport layer exists in its own repository. Nothing says how an
operation is carried on a WebTransport session, on its WebSocket fallback or as REST: which stream, which first bytes,
how a call ends, fails or is cancelled, how a session authenticates, drains and closes. Without that text the C# client,
the Dart client and the servers are three dialects.

## Evidence read

| Tag | Source |
| --- | --- |
| EI | the existing implementation of this protocol family that the first adopter runs today: the evidence, cited by file name and line; its own names are not repeated here (`AGENTS.md` rule 6) |
| EI-Dart | the existing Dart client of the same implementation, cited by file name and line |
| ADR nnnn | the adopter's architecture decisions: 0023 (one pipeline, three transports), 0027 (hub server interface, client class), 0028 (frame version 3), 0029 (problem details on every transport), 0049 (record hubs as duplex streams), 0059 (hub client binding: the `client` stream) and 0060 (hub client routing: groups, fan-out, 503) |
| plan | the owner's extraction plan, section 3 (surface every language supports) and section 0.1 (rulings of 2026-11-30) |
| Lock | `DESIGN-LOCK.md` D1, D3, D4, D7, D10, D14, D16, D19 |
| Catalog | `spec/catalog.md` sections 7 and 8, points P36 to P39 |
| Matrix | `spec/draft-matrix.md` (captured browser and client behaviour) |
| Quic | the QUIC and WebTransport repository: `docs/design/webtransport-lift.md` (caps and error codes), `docs/design/draft-matrix-impl.md` and `open-points.md` (Q2-Q10, Q2-Q19) |

What EI does on the wire, in short: one WebTransport session per service mount (EI transport host, lines 101-162),
one bidirectional stream per call, unidirectional streams never used (EI contract text, line 29), every frame a 24-byte
little-endian header (magic `4D 57`, version 3, content type, accept, kind, correlation, stream id, pattern) and a body
(EI frame I/O, lines 84-99), kinds 1 to 8 (EI frame kinds, lines 5-14), the operation addressed by its pattern text, one terminal frame
per call (a unary response, a stream end or an error), problem details as the error body (ADR 0029), browsers authenticated
by an in-band first call (EI session authentication, lines 41-206), a token in the URL refused (EI session authentication, lines 52-56),
the WebSocket fallback multiplexed by stream id on one socket (EI WebSocket multiplexer), no datagrams
(EI endpoint pipeline, lines 1598-1613), no resume and no version exchange.

## Defects of the source the specification does not copy

Each is a reason a decision below differs from EI; none is copied (NO HACKS).

| # | Defect (evidence) | What the specification does instead |
| --- | --- | --- |
| E1 | A push over the WebSocket ends in a 500, because the push binder writes no terminal frame and the multiplexer answers for it (EI WebSocket multiplexer, lines 252-255); over WebTransport the stream ends with no frame | push is the server-to-client shape of a hub, carried by the hub's client channel (section 8 of the specification); a client-to-server fire-and-forget shape does not exist |
| E2 | The browser client never cancels a server stream or a duplex: it closes its writer only (EI-Dart browser transport, lines 126-134), and there is no cancel on WebTransport | cancellation is a stream reset with a named code on WebTransport and a `RESET` frame on the WebSocket |
| E3 | A duplex that ends with FIN and no stream end is logged and answered as a server failure (EI endpoint pipeline, lines 1705-1708) | a missing `END` is a framing fault of the peer (`frame-error`), never a 500 |
| E4 | A delayed first frame is cut after 10 s on WebTransport and never on the WebSocket (EI WebTransport server, lines 414-421) | one first-frame deadline on both transports |
| E5 | The Dart frame reader treats a bad magic, version or length as "need more bytes" and hangs (EI-Dart frame buffer, lines 26-28) | every frame fault is a named refusal, with vectors |
| E6 | The problem body has one shape on MessagePack (nested `extensions`, EI problem-details formatter, lines 34-59) and another on JSON (flattened); the Dart client drops `extensions` | one `Problem` object with fixed members, one form per codec (D4) |
| E7 | Per-call headers (`Authorization`, `x-trace-id`) are added by the Dart interceptors and never reach the wire | the protocol has no per-call headers; credentials belong to the session |
| E8 | Each item may switch codec through its content-type byte (EI endpoint pipeline, lines 1729-1737), and patterns match case-insensitively with an optional leading `/` (EI pattern comparer, lines 31-32) | one codec per session, chosen at connect; the operation key compares byte for byte (D10: no case-insensitivity, no aliases) |
| E9 | A WebSocket frame for a stream id at or below the highest started id is dropped silently (EI WebSocket multiplexer, lines 170-176) | stream ids rise by exactly one; a frame for an id that is not open is a protocol violation, except the stragglers of a reset, which the reset handshake bounds |
| E10 | A REST success is 202 for every method but GET, documented as 200 (EI REST pipeline, lines 293-294); REST binds GET and DELETE requests from the query and form posts from the form (EI REST pipeline, lines 69-118) | 200 for every success; no query, form or header parameter (OT-CAT-060) |

## Decisions

Each decision: what, the evidence, the alternatives rejected, and what a flip would change.

### S1. One session per service mount

- **Decision.** A client opens one WebTransport session at `https://<authority>/<mount>` per service it calls, and every
  operation, hub and client channel of that service rides it. The path matches the catalog `mount` exactly, byte for
  byte; a query string or a fragment is refused. The WebSocket fallback is `wss://<authority>/<mount>-ws` (catalog
  8, OT-CAT-070).
- **Evidence.** EI maps one WebTransport path and one WebSocket path per pipeline (EI transport host, lines 101-162);
  EI-Dart keeps one session per URL (EI-Dart session registry, lines 133-163); plan 3.1 ("one connection per client per
  service carries every call and hub"); the catalog's `mount` and `-ws` rule.
- **Alternatives.** One session per hub (more sessions, and a Safari connection holds one session only:
  Quic Q2-Q19); one session for the whole catalog (the catalog has a mount per service, not per catalog). Prefix and
  case-insensitive matching (EI) is a second spelling of a path (D10).
- **The one-session limit.** A peer that announced the draft-13 line is held to one session per QUIC connection
  (Quic `draft-matrix-impl.md` 3.1). Because one session carries a whole service, the limit costs one QUIC connection
  per service and nothing else; a client never needs two sessions on one connection.
- **If flipped.** To one session per hub: the mount moves from the service to the hub in the catalog, and the client
  channel becomes the hub's session.

### S2. The application protocol token names the protocol major and the codec

- **Decision.** The client offers `opentransport.1.msgpack` or `opentransport.1.json` (or both, in its order of
  preference) in `WT-Available-Protocols` on WebTransport and in `Sec-WebSocket-Protocol` on the WebSocket; the server
  answers with exactly one of them (`WT-Protocol`, `Sec-WebSocket-Protocol`). The codec of every payload of the session
  is that one; nothing per frame chooses another. A request without an offer the server supports is refused (400).
- **Evidence.** D10 and D16 (no choice of form; one form per wire); the catalog's two envelope constants
  (`catalog.md` 2, P32); EI negotiates a session default from the CONNECT's `Content-Type` and `Accept`
  (EI payload negotiation, lines 15-31) and then lets each frame override it (E8). Chrome 158 and Firefox 161 send
  `wt-available-protocols` and expose the answer (Matrix 3, captured); the QUIC layer implements the selection
  (`WebTransportSessionRequest.Accept(protocol)`). D14: the hello carries only the catalog version, so the protocol
  version and the codec cannot ride it.
- **Alternatives.** A codec byte per frame (EI: a second form per message, refused); the codec in the hello (D14);
  the media type in a request header (browsers cannot set headers on a WebTransport CONNECT). Version numbers inside
  every frame (EI's version byte) are redundant once the session is negotiated.
- **Open.** Safari is not captured sending `WT-Available-Protocols` (P56); a Safari that cannot is served by the
  WebSocket fallback (D1).
- **If flipped.** To an optional token: a server must default the codec, which is a configuration point (D10).

### S3. Client-initiated bidirectional streams only

- **Decision.** Every stream of a session is a bidirectional stream the client opens. Unidirectional streams,
  server-initiated streams and datagrams are not used in this version; a peer that receives one closes the session
  (`protocol-violation`).
- **Evidence.** EI never uses unidirectional streams (EI contract text, line 29, a server-stack defect), the Rust client refuses
  server-initiated streams, and EI has no datagrams (EI endpoint pipeline, lines 1598-1613). Server-to-client calls ride a
  stream the client opened (ADR 0059). P39: datagrams are not in the catalog.
- **Alternatives.** Server-initiated streams for pushes (no evidence, and the browser API delivers them through a
  second reader the clients do not have); datagrams for marked operations (P65, later, needs a lock decision).
- **If flipped.** A server-initiated push stream needs its own first frame and a client accept loop in every client.

### S4. A control stream with a hello

- **Decision.** The first stream of a session is the control stream. The client writes `HELLO` with the catalog
  version it was generated from (`info.version`, `"<major>.<minor>"`); the server answers `HELLO` with its own. The
  majors must be equal, otherwise the server closes the session (`version-mismatch`); the minors may differ (a minor only
  adds, and an operation the server lacks is `unknown-operation`). The control stream lives as long as the session and
  also carries authentication and drain.
- **Evidence.** D14 ("The hello carries only the catalog version, and minor versions may only add"); OT-CAT-003 and
  OT-CAT-100; plan 3.14 ("a mismatch is a ProblemDetails, never a silent downgrade"). EI has no hello; its only version
  marker is the frame version byte.
- **Alternatives.** A catalog endpoint or a catalog hash (D14 says the version only; a hash would refuse every
  compatible minor); the version in a header (browsers cannot set one).
- **If flipped.** To a catalog hash: any minor addition breaks every older client, which OT-CAT-100 means to allow.

### S5. Credentials travel in the session

- **Decision.** The client authenticates with `AUTHENTICATE` (a bearer token of at most 8,192 bytes) on the control
  stream, right after `HELLO`. The server answers `AUTHENTICATED` with the credential's remaining lifetime, or a
  `PROBLEM` (401) and a session close (`unauthenticated`). The client opens no operation stream before `AUTHENTICATED`.
  A CONNECT or upgrade that carries an `Authorization` header, a credential in the query string, or a cookie the server
  would read as a credential is refused. The client renews the credential in place with `REFRESH` (S5a); without a
  renewal the session ends at the credential's expiry (`auth-expired`). REST carries the token in
  `Authorization: Bearer`, per request; REST credential validation is bounded by `credentialValidationDeadline` (default
  10 s, at most 30 s; no answer on a client abort; 401 `unauthenticated` for a token revoked meanwhile, once the
  validator has returned its subject; 500 `internal-error` when the deadline passes or the validation ends without a
  result; a late result is discarded, OT-SES-835). A validator of `AUTHENTICATE` that does not return within the same
  `credentialValidationDeadline`, counted from its call (P146), or that throws, closes the session `internal-error` with the code name
  only and no `PROBLEM`; its late result is dropped (OT-SES-227, P80). A refused token stays the `PROBLEM` and
  `unauthenticated`.
- **Evidence.** Browsers cannot set headers on a WebTransport CONNECT or a WebSocket upgrade, and the WebTransport
  fetch omits cookies, so EI authenticates browsers in-band (EI authenticate request, lines 13,
  EI session authentication, lines 41-47,161,200-206: a 16 KiB frame, an 8 KiB token, `{expiresAt}` back, within
  its handshake timeout of 10 s, EI transport limits, lines 104-108); a token in a URL is 400 (EI session authentication, lines 52-56).
  Under the unified `security.roles` model (`catalog.md` 8.2, C32, P135), empty `roles: []` and omitted
  `service.security` are fail-closed deny-all (401 without credentials, 403 when authenticated), and an anonymous
  session (null token) can call only operations whose effective `security.roles` is `null` (`catalog.md` OT-CAT-120).
- **Alternatives.** The CONNECT `Authorization` header for native clients beside the in-band path (EI does both: two
  carriers, and the native path differs from the browser path that every browser test covers; P57); cookies (cross-site
  WebSocket hijacking, and WebTransport omits them); a token in the query (it lands in logs and proxies; refused
  everywhere).
- **If flipped.** To allowing the header: a server accepts either carrier and must refuse a session that uses both.

### S5a. Credential refresh in place (owner requirement, 2026-12-02)

The requirement, as relayed: a session is never torn down because its access token expires; the client renews the
credential on the open session and the server keeps every piece of session state (hub instances, group membership,
client channels, record streams, caches) attached. The trigger is real: the source implementation ends a session at
the token's expiry, so a client whose tokens live 300 s loses every live stream (voice included) every five minutes.

**Evidence: today's existing implementation** (its main branch of 2026-12-02):

- EI session authentication, lines 25-32: "a session is authorized once ... and it ends when that token expires, or after
  its maximum session lifetime, whichever is first"; lines 89-98 computes that end from the CONNECT's principal, lines 180-196 from the
  in-band token; lines 214-224 (its end-at computation) cancels the session's lifetime token at that instant (`CancelAfter`), which aborts
  every stream of the session.
- EI WebTransport server, lines 166-193 and EI WebSocket server, lines 131-166 apply the end-at computation to every
  WebTransport session and WebSocket connection; EI transport host, lines 92-99 documents "A session ends when its
  token expires".
- The Dart client (EI-Dart session registry, lines 15-22): "the server ends the session when
  the token expires; the next call connects a new session with the token current then". Nothing renews a token on an
  open session; a second in-band authenticate is not a call the server knows.

**Evidence: the model the owner named** (ASP.NET Core SignalR in .NET 11, "authentication refresh", as relayed from its
documentation; summarised, not copied): a server option enables refresh (off by default); an existing option closes a
connection when its token expires; a third caps how far a refreshed expiry may lie in the future, which also gives a
token without an expiry a known lifetime; a server callback receives the previous and the new principal, the new expiry
and the connection, and a `false` from it refuses the refresh (403) while the connection keeps its current identity. The
client posts the new token to a `/refresh` endpoint beside `/negotiate` (the connection token in the query, the bearer in
the normal header), which answers 200 with the new lifetime in seconds, 403 for a refused identity or policy, 404 for an
unknown connection, 400 for a bad request. The negotiate response reports the remaining lifetime so the client can
schedule the next refresh. The built-in check requires the same user (the first subject, name-identifier or UPN claim,
with the issuer). A refresh replaces the connection's principal in place: later hub calls see the new roles and
claims, a hub method already running keeps the principal it started with, the routing identity never changes, and a
hub hook runs after each refresh. A failed refresh neither closes the connection nor is retried by itself: the
connection goes on with the old credential until it expires. The clients call their token provider for a fresh token on
every refresh, refresh automatically by default a fixed margin (five minutes) before the reported expiry, expose a
manual refresh that returns the new lifetime, and raise events for success and failure. It needs protocol version 1 or
later, and proxies must forward `/refresh`.

**Decisions.**

- **Transport of the token.** `REFRESH` (`{token}`) on the control stream, the carrier `AUTHENTICATE` already uses, so it
  works identically on WebTransport and on the WebSocket and needs no URL, header or second endpoint (a proxy routes
  nothing new). The server answers `REFRESHED` (`{expiresIn}`) or a `PROBLEM` on the control stream. One `REFRESH` is
  outstanding at a time.
- **Lifetimes are relative.** `AUTHENTICATED` and `REFRESHED` carry `expiresIn`, the remaining lifetime as a `duration`
  (microseconds, design lock D14), never an instant: the client schedules from its own receive time and never compares
  clocks. The credential's expiry is the token's own exactly (the expiry the authentication reports, else `exp`, else
  what introspection reports), never stretched by a validator's clock tolerance (round 2, B3: the usual JWT handler
  accepts tokens five minutes past `exp`, which would make the lifetime zero or negative), capped by the server's maximum
  credential lifetime (default one hour), so a token without an expiry still has one; a token with no lifetime left is
  401; every session therefore has an expiry and the "no expiry" case
  does not arise. The one-hour absolute session lifetime of the source is gone: a session lives as long as it is
  refreshed.
- **When a client refreshes.** By default automatically, at `max(L/2, min(0.8 L, L - refreshBeforeExpiration))` after it
  read a lifetime `L` (`refreshBeforeExpiration` defaults to five minutes, as SignalR's): the earlier of 80 % of the
  lifetime and the margin, but never before half of it, so that a token shorter than the margin is not refreshed in a
  loop: with the five-minute margin a one-hour credential refreshes after 48 minutes (80 %), and a 300 s credential
  after 150 s (the margin would say "now", the floor says half).
- **Validation, in this order** (round 2, B1): the rate check first (five seconds since the last accepted refresh, 429),
  so a refused frame costs no signature check; then the token (signature, issuer, audience, a lifetime left, 401); the
  subject (`sub` with `iss`, 403 and close); a later capped expiry (409); the policy hook (403), whose default accepts
  only a newer token (a later `iat` when both have one), so one long-lived token cannot renew a session forever.
- **Different subject.** Refused, and the session is closed (`subject-changed`): a different person on an open session
  is a security event, not a renewal (the owner's choice). SignalR's behaviour, refuse and keep the old identity, is the
  alternative (P69).
- **Failure.** Any other refusal leaves the session as it was: it goes on with the current credential until that
  expires. The client may try again with a fresh token, backing off 5, 10, 20, 40, then 60 s (round 2, B2: a fixed 5 s
  retry is twelve frames a minute, which the ten-a-minute limit would close), and after a 409 it forces its token source
  to issue a new token instead of resending a cached one. Nothing retries by itself on the server.
- **Rate limit.** A refresh sooner than five seconds after the last accepted one is refused (429); more than ten
  `REFRESH` frames in a minute close the session (`overloaded`). Defaults, P70.
- **Atomic swap.** An accepted refresh replaces the session's principal and expiry in one step. Every later call, and
  every later inbound message of a record hub, is authorized with the new principal; a call already running keeps the
  principal it started with (SignalR). Because a stream can outlive many refreshes, the server re-runs the role gate, and
  for a record hub the record read check, on the streams that live on (server streams, duplexes and `file-download` calls
  still sending, client channels, record hubs) and ends a stream that no longer passes with 403 (an open anonymous server
  stream, duplex or `file-download` with `security.roles: null` bypasses OT-SES-312 and survives); a unary,
  client-stream or `file-upload` call in flight finishes with the principal it started with. The re-judge of one stream, including the terminal `PROBLEM`, is one
  deadline (`rejudgeDeadline`, five seconds when unset, greater than zero and at most 30 seconds). The handler owns
  the stream until it returns, so the `PROBLEM` follows that return and is not interleaved with the handler's writes.
  If the handler returns inside the deadline, exactly one `PROBLEM` 403 follows; if the deadline passes first, the
  stream is reset `internal-error` and no `PROBLEM` follows. A peer that never reads cannot hold the control loop
  or session teardown (OT-SES-259, P76). Hub instances, group
  membership, client channels and record streams stay; the routing identity does not change (the subject is the same).
- **A throwing refresh hook.** The hook after an accepted refresh is an application callback, not wire behaviour. The
  refresh does not need it. If the server runs it after `REFRESHED` and it throws, the credential replacement
  stands, the re-judge still runs, and the session closes `internal-error` with the code name only: no exception text,
  and no second answer on the control stream (OT-SES-260, P73).
- **Refresh validation deadline.** The credential validation of a `REFRESH` (step 2) and the refresh policy hook
  (step 5) share one deadline, the server option `credentialValidationDeadline` (10 seconds when unset, greater than zero
  and at most 30 seconds; the same option as for `AUTHENTICATE` and REST, P146). A judged refusal is that step's `PROBLEM` and the session stays open (OT-SES-255). If the
  deadline passes first, or the validator or the hook throws, the server discards the result, including a late
  completion, does not replace the principal, writes no control `PROBLEM`, and closes `internal-error` with the code
  name only. This is not the handshake timeout of OT-SES-222 (a `REFRESH` has arrived) and not the re-judge deadline of
  OT-SES-259 (that bounds work after acceptance). A validator that ignores cancellation, or a blocking hook, MUST NOT
  hold the control loop past the deadline (OT-SES-261, P79). This applies on every session transport.
- **Expiry.** At the expiry plus a grace (default five seconds, for the refresh in flight and the network), the server
  closes the session (`auth-expired`). There is no option to keep a session open past its credential (SignalR's default
  does): an expired credential on an open session is the gap this protocol exists to close (P71).
- **Mandatory.** Every server implements `REFRESH`; a client that does not refresh gets today's behaviour, a close at
  expiry. There is no switch to turn refresh off (D10 spirit: one behaviour, nothing to disagree on) (P72).
- **Anonymous sessions and roles** (owner decisions, P58 superseded by P135 / C32): `AUTHENTICATE` with a null token
  (from a client that has no token provider, or whose provider returns null, P139) opens a session that may call only
  operations whose effective `security.roles` is `null` (`catalog.md` OT-CAT-120); it has the cap as its lifetime and
  cannot be refreshed, and `allowAnonymous` gates only null-token `AUTHENTICATE`. `security.roles: null` is on an
  operation or, in format `1.1`, on a hub or a service (P141), overrides any parent `security` (no `anonymous-with-roles`
  refusal), and bypasses OT-SES-312; `security.roles: []` (or omitted `service.security`) is fail-closed deny-all (401
  when unauthenticated, 403 when authenticated).
- **Catalog.** Nothing: refresh is a property of the session, which serves one service; no hub or operation needs a
  policy of its own.

**Alternatives rejected.** A `/refresh` HTTP endpoint (SignalR): a second route per mount that a proxy must forward, a
token in a header the browser cannot set on the session's own request, and a correlation from the request to a session
by an id in the URL. A new session per token (the source's behaviour): the requirement forbids it. A refresh on any
stream (an operation): a refresh would then race with the control stream's ordering of `HELLO`, `AUTHENTICATE` and
`DRAIN`. Absolute instants (`expiresAt`): clock skew between peers moves the client's schedule.

**If flipped.** Different subject kept open: OT-SES-254 answers 403 and closes nothing. Refresh optional: a capability
in `AUTHENTICATED`. An option to outlive expiry: OT-SES-225 becomes a server choice and a client cannot rely on the close.
A different re-judge default or ceiling: OT-SES-259, the limits table and `refresh.json::refresh-demote-deadline-expires`.
A throwing hook that leaves the session open: OT-SES-260 loses the close, and `refresh.json::refresh-hook-throw-closes`
expects the session to stay up after the re-judge.
A different refresh-validation default or ceiling: OT-SES-261, the limits table and
`refresh.json::refresh-validation-deadline-expires`. A 500 `PROBLEM` that leaves the session open: a late success could
store a principal after a newer `REFRESH` had been judged (OT-SES-251).

**SignalR parity checklist.** One row per feature of the SignalR authentication refresh, so that none is dropped
unnoticed. `spec/session.md` Appendix A carries the same table.

| SignalR (.NET 11) | OpenTransport protocol 1 | Status |
| --- | --- | --- |
| `EnableAuthenticationRefresh` (server option, default off) | no option: every server implements `REFRESH` (OT-SES-257); a client that never refreshes gets the close at expiry | different (one behaviour, nothing for two peers to disagree on; P72) |
| `CloseOnAuthenticationExpiration` | always on: the session closes at expiry plus a grace (OT-SES-225); the grace length is the server option `expiryGrace` (default 5 s, at most 30 s) | different (no option to outlive the credential; P71) |
| `MaximumAuthenticationExpiration` | `maximumCredentialLifetime`, default one hour, at least 30 s and at most 24 h (OT-SES-224); also gives a token without an expiry a lifetime | different (the bounds are fixed) |
| `OnAuthenticationRefresh(AuthenticationRefreshContext)` returning false (403) | the refresh policy hook, check 5 of OT-SES-252: 403 `forbidden`, the session keeps its credential (OT-SES-255) | same |
| built-in same-user check (subject, name identifier or UPN, with the issuer) | check 3 of OT-SES-252: the subject and issuer (`sub` and `iss` for a JWT) | different (another subject also closes the session, OT-SES-254; P69) |
| `OnAuthenticationRefreshedAsync` hub hook | `onCredentialRefreshed` is an application callback, not a required wire behaviour (OT-SES-260): the session does not depend on it; a throw after `REFRESHED` leaves the credential committed, the re-judge still runs, and the session then closes `internal-error` with the code name only | different (an implementation surface; a throw is an internal failure, P73) |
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

### S6. One frame layout on every transport

- **Decision.** A frame is `type` (one byte), `length` (a QUIC variable-length integer, RFC 9000 section 16, in its
  shortest form) and `length` bytes of payload. A payload is one value in the session codec, the raw bytes of a file for `DATA`, or empty for `END` and
  `DRAIN`. On WebTransport the frames of a stream follow each other on that stream; on the WebSocket each binary message
  is a stream id (the same varint) followed by exactly one frame. The frame types are fixed (`HELLO` 0x01,
  `AUTHENTICATE` 0x02, `AUTHENTICATED` 0x03, `DRAIN` 0x04, `REFRESH` 0x05, `REFRESHED` 0x06, `OPEN` 0x10, `MESSAGE` 0x11, `END` 0x12, `PROBLEM` 0x13,
  `PUSH` 0x14, `DATA` 0x15, `RESET` 0x20 on the WebSocket only); any other type is refused. The payload ceiling is 16 MiB.
- **Evidence.** EI's frame carries a magic, a version, two codec bytes, a 64-bit correlation, a 32-bit stream id and the
  pattern on every frame of a call (EI frame I/O, lines 84-99): on WebTransport the stream already is the correlation and the
  stream id, and the session already fixed version and codec. ADR 0028 put the stream id in the frame so the WebSocket
  can multiplex; the specification keeps that one difference in a prefix of the WebSocket message. The 16 MiB ceiling and
  the 4 MiB default per operation are EI's (EI transport limits, lines 16-25, OT-WIRE-602). The QUIC varint is what every
  WebTransport stack already parses (Quic `Varint`).
- **Alternatives.** EI's v3 frame as it is (24 bytes of mostly redundant header per message, little-endian fields,
  a second codec choice per frame); HTTP/3 DATA-style frames with varint types (an extension space this protocol does
  not want: an unknown type is refused, never skipped); length-prefixed payloads without a type (then end and error need
  a codec-level envelope, which a JSON and a MessagePack session would spell differently).
- **If flipped.** To EI's v3 layout: section 3 of the specification and every vector change; the frame version byte
  returns and must be checked per frame.

### S7. An operation is addressed by its composed path

- **Decision.** `OPEN` names the operation by its composed path template exactly as the catalog composes it
  (`join(service.pattern, hub.pattern, operation.pattern)` with the `{name}` placeholders), compared byte for byte, and
  carries the path parameters as an object whose members are the parameters in path order, in their kinds' forms.
- **Evidence.** P37 ("the session addresses an operation by path alone, so GET and DELETE on one path would collide
  there"), OT-CAT-070 (a composed path is unique as a route template); EI addresses by pattern
  (EI endpoint pipeline, lines 458-463, `not_found` for an unknown one).
- **Alternatives.** A numeric id from the catalog (the catalog assigns none, and an index would move when a minor adds
  an operation); the concrete path with the values in it (URL text of every parameter, percent-encoding rules, and a
  route match on every call; the template plus typed values keeps one form per value, the one of section 4); the
  operation name (unique per scope only, so it needs the hub too).
- **If flipped.** To concrete paths: `OPEN` carries one string and the server matches it as REST does.

### S8. Message counts per shape, an explicit end, then FIN

- **Decision.** Every direction of an operation stream is a sequence of `MESSAGE` frames that ends with exactly one
  terminal frame, `END` (either side) or `PROBLEM` (server only), and the sender then finishes the direction (FIN on
  WebTransport). A FIN without a terminal frame, and any frame after one, is a framing fault (`frame-error`). Counts:
  unary, one request message when the operation has a `request` and none otherwise, one response message; server stream,
  one request message, any number of response messages; client stream, any number of request messages, one response
  message; duplex, any number both ways.
- **Evidence.** EI ends every call with exactly one terminal frame (plan 3.2) and the client sends FIN after its last
  frame (EI-Dart service client, lines 181-184,229-232,253-257); the per-shape counts are EI's binders
  (EI endpoint pipeline, lines 1100-1156, 1339-1379, 1479-1524, 1658-1737) and OT-CAT-060 (GET and DELETE have no
  request; every streaming shape has one).
- **Alternatives.** FIN as the only end on WebTransport (no truncation detection when a proxy or a stack ends a stream,
  and the WebSocket needs a frame anyway); an end frame on the WebSocket only (two framings).
- **If flipped.** Without `END`: the WebSocket binding needs a FIN flag per message, and a cut stream reads as a
  complete one.

### S9. Errors are one `Problem` object, terminal

- **Decision.** `PROBLEM` carries one `Problem`: `detail` (nullable text), `errors` (a list of `{message, path}`,
  `path` a JSON Pointer into the request value), `status` (an HTTP status of the catalog vocabulary, or 405 or 500),
  `title` and `type` (an absolute URI; the protocol's own problems are `https://opentransport.dev/problems/<code>` with the
  code as `title`). It ends the server direction of the stream. The same object is the REST error body
  (`application/problem+json`, `application/problem+msgpack`). A refusal of a payload names the reason code of section 4
  in `detail`. Validation failures are 422 with a non-empty `errors`. A server never puts exception text or a stack trace
  in any field.
- **Evidence.** ADR 0029 (RFC 9457 on every transport, in the session codec); OT-CAT-063 (the status vocabulary); EI's
  statuses and titles (EI endpoint pipeline, lines 458-463,529-533,852-858,890-901,921-927); plan 3.8 ("details never echo
  exception text"); E6.
- **Alternatives.** RFC 9457 with free extension members (a second shape per application, E6); a numeric error code
  instead of `type` (RFC 9457 names the type by URI); a non-terminal error frame (no evidence outside record hubs, see
  S14).
- **If flipped.** To free extensions: the `Problem` object becomes a `json` tree and loses the strict reader.

### S10. Cancellation and stream faults are stream resets with an 8-bit code

- **Decision.** Codes 0 `cancel`, 1 `refused`, 2 `frame-error`, 3 `too-large`, 4 `timeout`, 5 `overloaded`, 6
  `internal-error`. On WebTransport a client cancels with `RESET_STREAM` and `STOP_SENDING`, both with `cancel`; a server
  that will not read the rest of a request sends `STOP_SENDING`. On the WebSocket a `RESET` frame ends both directions and
  is answered by a `RESET` unless the answering side had already ended its direction. No terminal frame follows a reset.
  `refused` is the only code that promises the operation did not run.
- **Evidence.** The WebTransport stream error codes of draft 02 are 8 bits (0 to 255, mapped from `0x52e4a40fa8db`);
  later drafts widen them to 32 bits with the same mapping (Quic `Http3ErrorCode.cs:31-55`), so codes below 256 mean the
  same on every draft a browser speaks. EI cancels on the WebSocket with frame kind 8 (EI WebSocket multiplexer, lines 132-149) and has
  no cancel on WebTransport (E2).
- **Alternatives.** A cancel frame on WebTransport too (a reset is what the browser API offers, and it also frees the
  QUIC stream); 32-bit codes (draft-02 peers cannot carry them).
- **If flipped.** To a cancel frame on WebTransport: one more frame type, and a client must still reset to stop the
  bytes in flight.

### S11. Deadlines are the client's; both sides bound the rate of received frames

- **Decision.** No deadline travels on the wire. A client that gives up resets the stream with `cancel` and reports a
  timeout itself. A server resets a stream with `timeout` when `OPEN` has not arrived 10 s after the stream opened, or a
  frame it started reading comes in below 240 bytes in a second (P146; it was a flat 30 s for a frame, which cut off a large
  message on a slow link), or the request of a call with a single request does; on REST a quiet `client-stream` ends
  after 60 s without progress. A client judges every frame it receives on a session (other than handshake frames) by
  `minimumResponseRate` and `minimumResponseRateAfter` (14,400-byte parts, up to 273 s in hand, OT-SES-947) and 60 s
  without progress (`fileNoProgressTimeout` for a download, `messageWriteDeadline` otherwise, client pause not counted),
  resetting `cancel` on an operation stream or closing `protocol-violation` on the control stream (OT-SES-510). A
  session whose `HELLO` and `AUTHENTICATE` have not arrived
  within 10 s is closed (`handshake-timeout`), and a client bounds its whole handshake from session establishment by
  one configurable budget (`handshakeTimeout`, default 10 s, at most 30 s, `handshake-timeout`, `OT-SES-228`). A
  token provider that fails during the handshake closes the session `internal-error`.
- **Evidence.** EI's deadline wrapper closes the stream on the client and sends nothing (EI-Dart service client, lines 191-203);
  first-frame timeout 10 s, frame-read timeout 30 s, handshake timeout 10 s (EI transport limits, lines 104-132).
- **Alternatives.** A deadline field in `OPEN` (no evidence; clock skew between peers makes an absolute one wrong and a
  relative one is consumed by the network).
- **If flipped.** `OPEN` gains a duration member and the server enforces it with `timeout`.

### S12. Limits

- **Decision.** The specification names each limit, its default and the refusal; a server may be stricter, never
  looser: a frame ceiling of 16 MiB and a message limit fixed at 4 MiB in protocol 1 that a server may only lower (413
  `payload-too-large`; owner decision, round 2), control and `OPEN`
  frames 16 KiB, a token 8 KiB, 98 concurrent operation streams per session (`refused` beyond, so that the WebTransport layer's 100 streams, which count the control stream, never refuse first), 16 MiB buffered per
  session (`overloaded`), a client channel of 1,024 calls (503 `client-too-slow`), a credential lifetime of at most one hour (renewed by `REFRESH`, S5a).
- **Evidence.** EI transport limits (4 MiB, 16 MiB, 100 streams, 16 MiB buffered, one hour); Quic
  `MaxStreamsPerSession` 100, `MaxPendingIncomingStreams` 100, `MaxConnectionMemory` (`webtransport-lift.md` F12, Q2-Q8);
  ADR 0059 and 0060 (1,024 calls, 503).
- **If flipped.** Only the numbers in section 12 of the specification change.

### S13. Hubs and the client channel

- **Decision.** A hub instance lives for the session (and for one request on REST); nothing on the wire joins a hub.
  Operations of a hub are ordinary operations. The client channel of a hub is a stream the client opens with the key
  `<hub path>/client` and no parameters; the server writes one `PUSH` frame per server-to-client call, naming the
  `push` operation by its composed path and carrying a value of its `response` type, in the order the server sent them.
  An open while one is open is 409 `client-already-open`, and a channel that has fully ended may be opened again on the
  same session (owner decision, round 2: a whole reconnect would end a voice stream); the hub's effective roles apply
  (never `null`, because a hub whose effective `roles` is `null` declares no `push`; empty `[]` denies all authenticated callers with 403, while an anonymous session is 401
  `unauthenticated` at OT-SES-316); a
  client that cannot keep up (1,024 calls or 4 MiB queued, a call counted as queued until the transport has sent it,
  never handed to the transport beyond the stream's credit) is cut off with 503 `client-too-slow` and reopens the
  channel; nothing is dropped from a channel that stays open. Groups and
  routing are server-side and never on the wire.
- **Evidence.** ADR 0059 (one `client` server stream per connection, opened right after connect, 409, roles, ends with
  the connection, nothing dropped), ADR 0060 (groups server-side only, 503 `client_too_slow`, order per sender), catalog
  OT-CAT-061 (the `client` route is reserved; `push` is declared in a hub), P36; EI hub per connection
  (EI WebTransport server, lines 279-281).
- **Alternatives.** One stream per push (no order across pushes, which ADR 0059 rejected); a call union per hub as one
  item type (the catalog has one operation per server-to-client call); a join message (no evidence; the hub is the
  session's).
- **Catalog finding.** A `push` carried a `request` (OT-CAT-060) that nothing on the wire uses (P60); a `push` has none now (P60, P121).
- **If flipped.** To ADR 0059's open request: the catalog needs a type for it (P67).

### S14. Record hubs

- **Decision.** `Open` is a duplex operation. The server's first message is the record; every later message is the
  whole record after a change by any writer, the client's own included; each client message is applied in order;
  concurrent writers are last-writer-wins unless the hub refuses. A refusal the hub declares as a case of its response
  union keeps the stream open; any other refusal is a terminal `PROBLEM` (409 for a conflict) and the client reopens to
  resynchronise. When the record ceases to exist the server ends with `END`, after the response union's deletion case
  if it declares one. The client stops watching by cancelling. A record is upserted (owner decision, round 2): the
  `OPEN` of `Open` carries `RecordOpen { id: nullable<uuid> }` as its parameters object; a null id creates a record whose
  id the server assigns and sends first, a set id opens an existing one, and an unknown or invisible id is 404
  `record-not-found`. `Open` therefore has no path parameter, which needs a catalog change (P61).
- **Evidence.** ADR 0049 (the first item is the read, later items are pushed changes, inbound items are edits, nothing
  polls); D7 and D19 (patch type); OT-CAT-080; EI's record hubs answer a refused save with a `rejected` item and keep
  the stream (EI record hub, lines 317-336,350-357) and refuse a missing id (EI record hub, lines 186-194); no version on the
  wire (store change vectors are banned from client surfaces); the `rich` fixture's `surveyDeleted` case.
- **Open.** The catalog change of P61; a server version for optimistic concurrency (P62: last writer wins, and a hub that
  counts takes intent cases such as `increment`); whether a patch can clear a nullable member (P63).
- **If flipped.** Back to a path `id`: creation needs its own operation (the first default); a version adds a member to
  the record and a 409 on a stale patch.

### S15. Drain

- **Decision.** A server that wants a session to end writes `DRAIN` on the control stream, refuses new operation
  streams with `refused`, lets the open ones run up to its drain deadline and then closes the session (`going-away`).
  A client that reads `DRAIN` opens a new session for new calls.
- **Evidence.** Firefox ignores `WT_DRAIN_SESSION` and closes right after (Matrix 7, third-party text), the WebSocket has
  no drain, and the QUIC layer sends no GOAWAY yet (Quic Q2-Q10). One frame serves both transports.
- **If flipped.** To the transport's drain: the WebSocket binding needs its own message, and Firefox users lose the
  calls in flight.

### S16. Session close codes

- **Decision.** One table: 0 `done`, 1 `protocol-violation`, 2 `version-mismatch`, 3 `unauthenticated`, 4
  `auth-expired`, 5 `going-away`, 6 `handshake-timeout`, 7 `overloaded`, 8 `internal-error`, 9 `subject-changed`. WebTransport carries the
  code in the session close (32 bits) and the WebSocket as close code 1000 (`done`) or 4000 plus the code. The reason is
  the code's name, never peer-supplied text (the WebSocket allows 123 bytes, WebTransport 1,024).
- **Evidence.** WebTransport session close carries a 32-bit code and a reason of at most 1,024 bytes
  (Quic `Capsule.cs:16-49`); RFC 6455 reserves 4000 to 4999 for applications; EI sends only H3_NO_ERROR and 1000.
- **If flipped.** Only the table.

### S17. Reconnect: no resume

- **Decision.** A session that ends ends every stream. Nothing resumes: the client opens a new session, sends `HELLO`
  and `AUTHENTICATE` again, reopens client channels and record hubs (whose first message resynchronises), and repeats a
  call only when it was `refused`, or when it is a unary `GET` whose answer it did not receive.
- **Evidence.** EI has no resume and no idempotency key; a duplex is reopened and the first item is a fresh snapshot
  (ADR 0049). EI-Dart retries on 408, 503 and timeouts (EI-Dart interceptors, lines 83-117), which repeats non-idempotent calls;
  the specification narrows it.
- **If flipped.** Resume needs a session id, a replay buffer per stream and an idempotency key per call: new frames and
  new state on both sides.

### S18. REST projection

- **Decision.** An operation that lists `rest` is `<method> <base>/<composed path>` with each parameter as its canonical
  text, percent-encoded with uppercase hex where RFC 3986 requires it. A unary request body is the request value
  (`application/json` or `application/msgpack`, chosen by `Content-Type`, and the response by `Accept`); a stream body is
  the frame sequence of that direction (`MESSAGE`... `END`, or a `PROBLEM`) in the media type
  `application/vnd.opentransport.msgpack-frames` or `application/vnd.opentransport.json-frames` naming the payload codec. A `file-upload` body is the raw file or `multipart/form-data`, as the operation's definition fixes (OT-SES-814, P144). Every success is 200. Errors are
  the `Problem` object. Duplex, `push` and the client channel are 405. (Amended 2026-12-07, design lock D1, C17: so is an operation that does not list `rest`, a session-only operation of a hub included, OT-SES-800.) Each request gets its own hub instance. In the OpenAPI projection (`spec/session.md` 10.7), effective `security.roles: null` maps to `security: []` (no `x-roles`), non-empty `roles` maps to `security: [{"bearer": []}]` with `x-roles`, and deny-all `roles: []` maps to `security: [{"bearer": []}]` with `x-roles: []`.
- **Evidence.** D1; OT-CAT-060 to 063; plan 3.7 (200 for every method at the cut, 405, own hub instance); EI REST
  (EI REST pipeline, lines 207-294), whose NDJSON and MessagePack item streams have no way to report an error or a cut after
  the status line.
- **Alternatives.** NDJSON and concatenated MessagePack (no end marker, no error after the headers; P64).
- **If flipped.** The REST stream body becomes NDJSON and a cut stream reads as complete.

### S19. The WebSocket binding

- **Decision.** One socket per session; binary messages only; the stream id prefix; the control stream is id 0 and
  operation streams are 1, 2, 3 in the order the client opens them, each id exactly one more than the last; `RESET` and
  its answer; a ping every `keepAliveInterval`, 10 s (P146).
- **Evidence.** EI multiplexes one socket by stream id with rising ids (EI WebSocket multiplexer, ADR 0028), EI-Dart assigns
  ids from 1 at the first frame (EI-Dart WebSocket session, lines 52,71-76), the server pings every 15 s
  (EI WebSocket server, lines 106).
- **Alternatives.** One socket per call (the older EI; a TCP and TLS handshake per call); gaps in ids (E9).
- **If flipped.** Only section 11 of the specification.

### S20. Keep-alive

- **Decision** (owner-adopted, P77). Liveness on WebTransport is the QUIC layer's. The server option `keepAliveInterval`
  defaults to 10 s, its minimum is 1 s and its maximum is one third of `idleTimeout`; the interval in use is also at most one third of the idle timeout that the client advertises (P143). On a quiet session the server sends a QUIC PING
  (no payload) at least that often, because a browser exposes no QUIC PING; a client that controls its QUIC stack should
  send the same traffic. The server option `idleTimeout` defaults to 30 s, its floor is 30 s (three intervals of headroom
  at the 10 s default) and its ceiling is one hour, the maximum credential lifetime of section 12. A client that controls
  its QUIC stack uses those same idle-timeout bounds. A value outside the bounds is refused before serving: construction
  fails with an error, and no close code is sent. If the peer stops acknowledging, the QUIC idle timeout closes the
  connection with no session close code, and each side reports `going-away` (OT-SES-242). There is no ping frame and no
  session-level liveness frame. On the WebSocket the same two options apply, with the interval in use at most 10 s, because a side cannot see the idle
  timeout of its peer there (P146). A side that has received nothing for its `idleTimeout` closes the transport.
  That WebSocket close frame carries no status code and no reason, and each side reports `going-away`. Keep-alive traffic
  is below the session layer. It never counts as a `REFRESH` or as activity for a session deadline other than the QUIC
  idle timeout. A QUIC PING relies on the QUIC implementation's flood protection. A WebSocket ping is an RFC 6455 control
  frame subject to that control-frame payload limit (125 bytes) and carries none. This protocol adds no ping-storm limit.
- **Evidence.** EI-Dart native keep-alive 10 s and idle 30 s (EI-Dart native session, lines 58-59), server idle 30 s
  (EI transport limits, lines 111-115), WebSocket 15 s. The bounds, the silent-peer report and the absence of a ping-storm
  limit are the owner rulings recorded as P77.
- **If flipped.** A new close code, a session ping frame, or a rate limit on keep-alive traffic is a protocol change
  (P77). A floor below 30 s, or an idle timeout past one hour, changes OT-SES-021 and the limits table.

## What the protocol does not have (later, each needs a decision first)

Resume, datagrams, server-initiated streams, result-returning client calls (ADR 0059 did not
build them), per-call metadata or headers, deadlines on the wire, compression, priorities, a catalog download endpoint,
and the split-direction REST projection of a duplex (plan 0.1 ruling 6, "nice to have").

## Consumers

The server pipeline (OpenEndpoints) implements sections 2 to 12 of the specification on the server side; the proxy
routes a session by its mount and never reads frames beyond the WebSocket prefix; the C# client (S7b) and the
Dart client (S5b) implement the client side; the OpenAPI emitter reads section 10.
