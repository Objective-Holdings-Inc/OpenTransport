<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# WebTransport over HTTP/3: draft capability matrix

Status: seeded by the draft capture spike (D1). Every cell names where it comes from. Where a
capture and another source disagree, the capture wins.

A server identifies the draft a peer speaks and speaks that draft, several at once (DESIGN-LOCK D3).
This table is the capability record that decision rests on; the detection rules in section 6 are
proposed text for `protocol.md` section 14.

## 1. How to read the cells

| Tag | Meaning |
| --- | --- |
| captured | recorded from a real client by `tools/DraftCapture`; the file is named in section 3 |
| from-third-party-README | taken from a third-party repository's text or source; not checked against a client here |
| from-IETF-text | read in the draft text (the datatracker archive copy of that revision) |
| unknown | nobody has shown it; the runbook in `tools/DraftCapture/README.md` says how to find out |

Capture file names are relative to `conformance/captures/`. `<client>-<profile>-<n>.json` is one QUIC
connection of one run; a Firefox run has two connections (section 3).

## 2. Per-draft table

The WebTransport SETTINGS codepoint is what separates drafts on the wire. Draft 06 and earlier keep
`0x2b603742`; each later line changes it (draft-17 section 7.1 says so: the draft version is negotiated
by the codepoint, and a peer sends one setting per draft version it supports).

| Draft | WebTransport SETTINGS | Request header | `:protocol` | Datagram setting | Session limit semantics | Who speaks it |
| --- | --- | --- | --- | --- | --- | --- |
| 02 | `0x2b603742` (ENABLE_WEBTRANSPORT) = 1, both sides (from-IETF-text); extended CONNECT is implied, no `0x8` needed (from-IETF-text); Chrome sends no `0x8` and accepts a server without it (captured); Firefox sends `0x8` (captured) | `Sec-Webtransport-Http3-Draft02: 1`, server replies `Sec-Webtransport-Http3-Draft: draft02` (from-IETF-text); both browsers send the request header (captured); both accept a `200` without the reply header (captured) | `webtransport` (from-IETF-text, captured) | none named in the WebTransport text (from-IETF-text); both browsers send `0x33`=1 and `0xffd277`=1 and accept either one from the server (captured) | none defined (from-IETF-text); one session per connection in practice (from-third-party-README) | Chrome 158.0.8127.88, Firefox 161.0 (captured) |
| 03 | as 02 (from-IETF-text) | as 02 (from-IETF-text) | `webtransport` (from-IETF-text) | as 02 (from-IETF-text) | as 02 (from-IETF-text) | unknown |
| 04 | `0x2b603742` and SETTINGS_MAX_WEBTRANSPORT_SESSIONS `0x2b603743` (from-IETF-text) | as 02 (from-IETF-text) | `webtransport` (from-IETF-text) | none named in the WebTransport text (from-IETF-text) | server MUST send the max-sessions setting; default 0 means none (from-IETF-text) | unknown |
| 05 | as 04 (from-IETF-text) | as 02 (from-IETF-text) | `webtransport` (from-IETF-text) | SETTINGS_H3_DATAGRAM = 1 required, cited from section 2.1.1 of the HTTP datagram specification, which is `0x33` in RFC 9297 (from-IETF-text); QUIC `max_datagram_frame_size` > 0 required (from-IETF-text) | as 04 (from-IETF-text) | unknown |
| 06 | `0x2b603742` = 1 and WEBTRANSPORT_MAX_SESSIONS `0x3c48d522` (from-IETF-text); the draft is negotiated by the codepoint of the first (from-IETF-text) | none in the text (from-IETF-text); Chrome 158 and Firefox 161 still send the draft-02 header (captured) | `webtransport` (from-IETF-text) | as 05 (from-IETF-text) | server MUST send max sessions; default 0 (from-IETF-text) | unknown |
| 07 | WEBTRANSPORT_MAX_SESSIONS `0xc671706a`, both sides send a value above 0, the client's value is not significant; ENABLE_WEBTRANSPORT is gone; `0x8` = 1 required (from-IETF-text) | none (from-IETF-text) | `webtransport` (from-IETF-text) | `0x33` = 1 and QUIC datagrams required (from-IETF-text) | the value is the number of concurrent sessions the endpoint accepts (from-IETF-text) | Safari 26 (from-third-party-README); no capture |
| 08 | as 07 (from-IETF-text) | none | `webtransport` | as 07 | as 07 | as 07 |
| 09 | as 07 (from-IETF-text) | none | `webtransport` | as 07 | as 07 | as 07 |
| 10 | as 07 (from-IETF-text) | none; `WT-Available-Protocols` and `WT-Protocol` appear (from-IETF-text) | `webtransport` | as 07; the RESET_STREAM_AT transport extension is required (from-IETF-text) | as 07 | as 07 |
| 11 | as 10 (from-IETF-text) | as 10 | `webtransport` | as 10 | as 07 | as 07 |
| 12 | as 10; adds SETTINGS_WEBTRANSPORT_INITIAL_MAX_DATA `0x2b61`, ..._STREAMS_UNI `0x2b64`, ..._STREAMS_BIDI `0x2b65` (from-IETF-text) | as 10 | `webtransport` | as 10 | max sessions plus flow-control capsules (WT_MAX_STREAMS `0x190B4D3F` and `0x190B4D40`, WT_MAX_DATA `0x190B4D3D` and the blocked capsules) (from-IETF-text) | as 07 |
| 13 | WT_MAX_SESSIONS `0x14e9cd29`; a server MUST also send `0x8` = 1; client sends a value above 0 (from-IETF-text) | `WT-Available-Protocols` / `WT-Protocol` (from-IETF-text) | `webtransport` | as 10 | a value of 1 on either side means one session and no flow control; above 1 on both sides turns flow control on (from-IETF-text) | Safari 26 (from-third-party-README); no capture |
| 14 | as 13 (from-IETF-text); empty `reset_stream_at` QUIC transport parameter from both sides (from-IETF-text) | as 13 | `webtransport` | as 13 | as 13 | as 13 |
| 15 | WT_ENABLED `0x2c7cf000` replaces max sessions; initial-max settings `0x2b61`, `0x2b64`, `0x2b65` (from-IETF-text) | `WT-Available-Protocols` / `WT-Protocol` (from-IETF-text) | `webtransport-h3` (from-IETF-text) | `0x33` = 1, QUIC datagrams and `reset_stream_at` (from-IETF-text) | no session-count setting; limits come from the initial-max settings and capsules (from-IETF-text) | no browser yet (from-third-party-README) |
| 16 | as 15 (from-IETF-text) | as 15 | `webtransport-h3` | as 15 | as 15 | as 15 |
| 17 | WT_ENABLED `0x20b8933b` = 1 (a value above 1 is H3_SETTINGS_ERROR for a client); a server sends it; a client sends one per draft version it supports; initial-max settings `0x2b61`, `0x2b64`, `0x2b65` (from-IETF-text) | `WT-Available-Protocols` / `WT-Protocol` (from-IETF-text) | `webtransport-h3` (from-IETF-text) | `0x33` = 1, QUIC `max_datagram_frame_size` > 0, empty `reset_stream_at` parameter (from-IETF-text) | as 15 | no browser yet (from-third-party-README) |

Other codepoints in the same texts, for the capability table: WT_CLOSE_SESSION capsule `0x2843`,
WT_DRAIN_SESSION capsule `0x78ae` (from draft 07 on), WebTransport unidirectional stream type `0x54`
and bidirectional signal `0x41` (every draft). Chrome sends the `0x2843` capsule on close and
Firefox did not (section 3).

The third-party table this one replaces lists drafts 07 to 11 and 13 to 14 and leaves out 12; the text
puts 12 under `0xc671706a`. It also says Chrome and Firefox speak "02 to 06". A handshake cannot tell
draft 02 from drafts 03 to 05: the codepoint and the header are the same in all four texts. What the
captures show is the 02 line.

## 3. What each client sends (captured)

| Client | Version | Capture files |
| --- | --- | --- |
| Chrome (Linux, headless) | 158.0.8127.88 | `chrome-*.json` |
| Firefox (Linux, headless) | 161.0 | `firefox-*.json` |
| `wtransport` Rust crate | 0.7.2 on `quinn-proto` 0.11.19 | `rust-wtransport-*.json` |
| `wtransport` Rust crate (from a Mac) | 0.7.2, macOS 27.2.1 | `conformance/captures/mac/mac-rust-*.json` (9 profiles) |
| `open_transport` Dart client (Rust `quinn` 0.11.12 core, from a Mac) | 0.1.0, Dart 3.14.0, Flutter 3.50.1 | `conformance/captures/mac/mac-dart-all-1.json`, `mac-dart-draft02-1.json` (the other 7 profiles were refused by the client, so there is no capture) |
| Safari (macOS) | 27.2 | `conformance/captures/safari/apple-safari-*-1.json` (round one, 7 failing profiles) and `apple2-safari-*-1.json` (round two, 7 of 8 profiles incl. the passing CONNECT requests) |
| Other Apple clients (iOS Safari, Network.framework) | | not captured |

| Client | SETTINGS the client sends (id = value) | CONNECT request fields |
| --- | --- | --- |
| Chrome 158.0.8127.88 | `0x1`=65536, `0x6`=16384, `0x7`=100, `0x33`=1, `0xffd277`=1, `0x2b603742`=1, one GREASE entry; no `0x8` (`chrome-all-1.json`) | `:method CONNECT`, `:scheme https`, `:authority`, `:path`, `:protocol webtransport`, `sec-webtransport-http3-draft02: 1`, `origin` |
| Firefox 161.0 | `0x1`=65536, `0x7`=20, `0x2b603742`=1, `0xffd277`=1, `0x33`=1, `0x8`=1; a GREASE frame follows on the control stream (`firefox-all-1.json`, `firefox-all-2.json`) | as Chrome, plus `sec-fetch-dest: webtransport`, `sec-fetch-mode`, `sec-fetch-site`, `user-agent`, `accept*`, `priority: u=4`, `pragma`, `cache-control` |
| `wtransport` 0.7.2 | `0x2b603742`=1, `0x33`=1, `0x1`=0, `0xc671706a`=1, `0x8`=1, `0x7`=0; order changes between runs (`rust-wtransport-all-1.json`) | `:authority`, `:method CONNECT`, `:path`, `:protocol webtransport`, `:scheme`; no draft header, no `origin` |
| `open_transport` 0.1.0 (Dart, Mac) | `0x1`=0, `0x7`=0, `0x8`=1, `0x33`=1, `0xffd277`=1, `0x2b603742`=1 (`mac-dart-all-1.json`) | `:protocol webtransport`, `sec-webtransport-http3-draft02: 1`; it speaks the draft-02 line like Chrome. Against the seven profiles that did not advertise the draft-02 enable codepoint it refused before sending a CONNECT: `WebTransportException: the server's HTTP/3 SETTINGS do not enable WebTransport` (which codepoint it needs is inferred from which runs connected, not read from its source) |
| `wtransport` 0.7.2 (Mac) | the same six settings as on Linux (`0x1`=0, `0x7`=0, `0x8`=1, `0x33`=1, `0x2b603742`=1, `0xc671706a`=1) in all 9 profiles; it connected to every one | as on Linux |
| Safari 27.2 (macOS) | `0x1`=16383, `0x7`=100, `0x33`=1, GREASE, `0x14e9cd29`=1, `0xc671706a`=1, `0x2b61`=8388608, `0x2b64`=100, `0x2b65`=100 (`apple-safari-all-1.json`); no `0x2b603742`, no `0xffd277` | none: Safari rejected the server's SETTINGS in 7 of 9 profiles before any CONNECT; it connected in `draft07` (`0x33`, `0xc671706a`) and in `0xc671706a`-only; it refused `all`, `draft02`, `draft13`, `draft15`, `draft17`, `none` and `0x14e9cd29`-only with `WebTransportError source=session` |

More captured behaviour:

- Chrome and Firefox both send `wt-available-protocols: "proto-a", "proto-b"` when the page passes
  `protocols`, accept `wt-protocol: "proto-a"` in the `200`, and expose it as `transport.protocol`
  (`chrome-wt-protocols-1.json`, `firefox-wt-protocols-1.json`). Both still send `:protocol
  webtransport` and the draft-02 header, so the protocol header is not specific to the 07 line.
- Chrome sends a GREASE capsule and then WT_CLOSE_SESSION `0x2843` on the request stream when the page
  closes the session. Firefox sent no capsule and closed the QUIC connection with `H3_NO_ERROR`
  (`0x100`). `wtransport` closed the QUIC connection with the application code it was given.
- Firefox opens two QUIC connections for one session; the second carries only control and QPACK
  streams (`firefox-all-2.json`).
- Chrome opens one extra unidirectional stream that sends nothing (probably its QPACK decoder stream, type byte not
  yet written); the capture shows it as unidentified.
- Both browsers write WebTransport streams as specified: signal `0x41` for bidirectional and stream
  type `0x54` for unidirectional, followed by the session id (the id of the CONNECT stream, 0 here).
- `wtransport` 0.7.2 does not read the server's WebTransport settings: it sent its CONNECT to every
  profile, including `none` (`rust-wtransport-none-1.json`).
- The QUIC version is not exposed by the server's QUIC stack, so no capture records it (unknown).

## 4. What the server must do to make each client connect (captured)

Server SETTINGS in every run: the base (`0x1`=0, `0x7`=0, `0x8`=1) plus the listed codepoints, unless
the row says otherwise. "ready" means the browser reached `ready` and opened streams; "refused" means
no CONNECT reached the server. Run files are `<client>-<name>-<n>.json`.

| Run name | Server advertises | Chrome 158 | Firefox 161 | `wtransport` 0.7.2 |
| --- | --- | --- | --- | --- |
| `all` | every codepoint of every draft | ready | ready | CONNECT, `200` |
| `draft02` | `0xffd277`, `0x2b603742` | ready | ready | CONNECT, `200` |
| `draft02-rfc9297` | `0x33`, `0x2b603742` | ready | ready | CONNECT, `200` |
| `draft07` | `0x33`, `0xc671706a` | refused | refused | CONNECT, `200` |
| `draft13` | `0x33`, `0x14e9cd29` | refused | refused | CONNECT, `200` |
| `draft15` | `0x33`, `0x2c7cf000` | refused | refused | CONNECT, `200` |
| `draft17` | `0x33`, `0x20b8933b`, `0x2b61`, `0x2b64`, `0x2b65` | refused | refused | CONNECT, `200` |
| `none` | base only | refused | refused | CONNECT, `200` |
| `all-no-quic-datagrams` | as `all`, without the QUIC datagram transport parameter | ready (`maxDatagramSize` 0) | refused | CONNECT, `200`; datagram send fails |
| `only-enable-webtransport` | `0x2b603742` only | refused | refused | not run |
| `no-connect-protocol` | no base: `0x2b603742`, `0x33` | ready | refused | not run |
| `no-connect-protocol-ffd277` | no base: `0x2b603742`, `0xffd277` | ready | refused | not run |
| `datagram-codepoints-only` | `0x33`, `0xffd277`, no WebTransport codepoint | refused | refused | not run |
| `wt-codepoint-zero` | `0x2b603742`=0 and both datagram codepoints | refused | refused | not run |
| `datagram-codepoints-zero` | `0x2b603742`=1 and both datagram codepoints = 0 | refused | refused | not run |
| `draft02-no-response-header` | as `draft02`, reply without the draft header | ready | ready | not run |
| `spki-flags` | as `all`; Chrome trusted by `--ignore-certificate-errors-spki-list` and forced QUIC | ready | n/a | n/a |

Findings for a server that serves these clients:

- The 02 line needs `0x2b603742`=1 and one datagram codepoint (`0x33` or `0xffd277`, either) with value 1.
  Advertising the later lines' codepoints is harmless: Chrome and Firefox accepted a server that sent
  all of them (`all`). A server therefore sends the union up front, because it speaks first.
- Firefox additionally needs `0x8`=1 and the QUIC `max_datagram_frame_size` transport parameter.
  Chrome needs neither, and without QUIC datagrams it reports `maxDatagramSize` 0.
- Neither browser needs the `Sec-Webtransport-Http3-Draft: draft02` reply header.
- Firefox's refusal without QUIC datagrams is `Http3Session::ProcessEvents - WebTransport 0` in its own
  log; with them it logs `WebTransport 1` (`firefox-161.0-neqo-negotiation-log.txt`). A different
  QUIC stack that advertises datagrams gets the CONNECT from Firefox (`firefox-161.0-positive-control-request.txt`).
  The third-party Firefox source says the same: the check needs the peer's datagram size above 0,
  `H3_DATAGRAM`=1, `0x8`=1 and `0x2b603742`=1 (from-third-party-README; neqo `neqo-http3`, read on 2026-11-30,
  the current main branch and not the 161.0 tag).
- Both browsers refuse every single-draft profile of a later line: they speak the 02 line only
  (`draft07`, `draft13`, `draft15`, `draft17`).
- `wtransport` 0.7.2 connects regardless; its settings carry two lines at once (`0x2b603742` and
  `0xc671706a`) and no draft header. A server choosing "the highest version both support" picks the
  07 line for it and gets a request with no header, which is correct for that line.

## 5. QUIC-layer prerequisites

| Requirement | Chrome 158 | Firefox 161 | `wtransport` 0.7.2 | Draft text |
| --- | --- | --- | --- | --- |
| server advertises `max_datagram_frame_size` | not needed to reach ready (captured) | needed (captured) | not needed to connect; datagram send fails without it (captured) | required from draft 05 (from-IETF-text) |
| server advertises `reset_stream_at` | not advertised in any run; all connected (captured) | same (captured) | same (captured) | required from draft 10 (from-IETF-text) |

System.Net.Quic has no public datagram surface and no `reset_stream_at` setting. `DraftCapture` turns
datagram receive on for every connection through msquic's global settings (`MsQuicDatagrams.cs`); with
it the `wtransport` client reports a maximum datagram size of 1412 bytes and queues a datagram, without
it `peer does not support datagrams`. Any server on this stack needs the same step to serve
Firefox and any draft 05 or later peer. A server cannot count received datagrams on this stack.

## 6. Detection rules (proposed for `protocol.md` section 14)

1. The server sends its SETTINGS first, so it advertises the union of the codepoints it supports,
   each once (a repeated id is a connection error). Every captured client accepted the union.
2. After the peer's SETTINGS arrive, collect the draft codepoints the peer sent with a value of at
   least 1: `0x2b603742`, `0xc671706a`, `0x14e9cd29`, `0x2c7cf000`, `0x20b8933b`. The draft in use
   is the highest one both sides support (draft-17 section 7.1). Drafts 04 to 06 put a max-sessions
   setting (`0x2b603743`, `0x3c48d522`) next to `0x2b603742`; no peer was observed sending them.
3. Unknown ids, including GREASE ids of the form `0x1f * N + 0x21`, are ignored; they are always
   present in browser SETTINGS.
4. For the `0x2b603742` line, the request header `sec-webtransport-http3-draft02: 1` is the
   confirmation, and the reply carries `sec-webtransport-http3-draft: draft02`. For a later line the
   header is absent and the `:protocol` token confirms: `webtransport` up to draft 14,
   `webtransport-h3` from draft 15. A mismatch between the line chosen from SETTINGS and the token
   refuses the request.
5. A request is not processed before the peer's SETTINGS arrive (all drafts).
6. `WT-Available-Protocols` and `WT-Protocol` are honoured on every line the browsers send them on,
   which includes the 02 line (captured).

## 7. Quirks

Reproduced here (captured): Firefox needs QUIC datagrams and `0x8`; Chrome needs neither;
Firefox sends no close capsule and closes the QUIC connection with `H3_NO_ERROR`; Firefox opens two
connections; `wtransport` 0.7.2 ignores the server's WebTransport settings.

To verify (from-third-party-README, not reproduced; Safari was not available):

- Safari 26 offers drafts 07 and 13 but connects only if the server advertises 07.
- Safari's network process crashes if an unknown frame follows WT_CLOSE_SESSION (WebKit bug 327834).
- Firefox ignores WT_DRAIN_SESSION and closes the QUIC connection right after a session closes
  (the second half is consistent with the capture above; the drain part is not tested).
- Advertising a maximum of 0 sessions to a draft-02 client is a bug in some servers
  (`hyperium/h3` issue 355).
- An earlier note said the stock `wtransport` client sends only `0x33`; the capture shows six
  settings (section 3), so that is wrong for 0.7.2.

## 8. Not yet known

- Safari on iOS and Apple-native clients: not captured. For macOS Safari 27.2 the only profiles that connected are those that advertise `0xc671706a` WITHOUT the newer draft-13 codepoint `0x14e9cd29`; which extra codepoint or missing setting makes `all` fail is not isolated (bisect profiles are open: `0x33`+`0xc671706a`+`0x14e9cd29`, `+0x2b603742`, `+0xffd277`, `+ the 0x2b6x flow-control settings`). The CONNECT of a passing run (headers, `:protocol`) is not captured yet. The Dart client was captured from a Mac (section 3); its exact accept rule for the server's SETTINGS is inferred, not read from source.
- What Chrome and Firefox do against a server that requires the max-sessions setting of drafts 04 to 06,
  and whether they differ between drafts 02 and 05 on anything a handshake shows.
- Whether any client speaks drafts 15 to 17 today; neither browser did in these captures.
- The QUIC version each client uses.
- Per-codepoint requirements of Firefox's datagram check beyond "either `0x33` or `0xffd277`".
- The values clients accept for the max-sessions settings of the 07 and 13 lines (only the Safari line
  sends them; `wtransport` sends `0xc671706a`=1 and ignores ours).

## 9. Recommended static server SETTINGS (from captures, 2026-11-30)

Evidence: Chrome 158 and Firefox 161 (accept `all`), Safari 27.2 (round two), `open_transport` Dart client and
`wtransport` 0.7.2 (accept `all`/`draft02`). One static set serves the three browsers and our Dart client:

| Setting | Value | Why |
| --- | --- | --- |
| `0x1` QPACK_MAX_TABLE_CAPACITY | 0 | base (all clients accepted it) |
| `0x7` QPACK_BLOCKED_STREAMS | 0 | base |
| `0x8` ENABLE_CONNECT_PROTOCOL | 1 | required by Firefox and by drafts 07 and later |
| `0x33` H3_DATAGRAM (RFC 9297) | 1 | Chrome, Firefox and Safari |
| `0xffd277` H3_DATAGRAM (draft) | 1 | Chrome, Firefox (draft-02 era) |
| `0x2b603742` ENABLE_WEBTRANSPORT | 1 | Chrome, Firefox, the Dart client (draft-02 line) |
| `0xc671706a` WEBTRANSPORT_MAX_SESSIONS | 1 | Safari (draft-07 line): REQUIRED for Safari |
| `0x14e9cd29` WT_MAX_SESSIONS | 1 | optional: tolerated by Safari next to `0xc671706a` (round two `d02+07+13`) |

Plus the QUIC transport parameter `max_datagram_frame_size` (Firefox sends no CONNECT without it). The exact
set of the first six rows plus `0x14e9cd29` is the `d02+07+13` profile, which Safari accepted; Chrome and Firefox
accept its superset `all` (captured), so their acceptance of this exact set is inferred and should be re-run
with the same tool when the server layer exists. `0x2c7cf000` (draft 15 and 16) is tolerated next to
`0xc671706a` (`d07+15`) but no client speaks it today, so it is not needed.

**Never advertise `0x2b61`, `0x2b64`, `0x2b65` (the draft-17 style flow-control settings) in the static set**:
Safari 27.2 refuses the session when it sees them (`d07+17`, `d13+flow`, `all`), although it sends them itself.
Whether `0x20b8933b` (draft-17 WT_ENABLED) alone breaks Safari is untested.

Per-peer SETTINGS (read the client's SETTINGS first, then answer) is therefore NOT needed for the three browsers
and the Dart client. It becomes necessary only when a draft-15 to draft-17 client appears: the flow-control
settings and `0x20b8933b` must then be sent only to a peer that itself sent `0x20b8933b` (Safari does not).
