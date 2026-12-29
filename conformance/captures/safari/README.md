<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
# Safari captures (macOS), 2026-11-30

Captured on a Mac (Safari 27.2) against the DraftCapture server on a Linux host in the same network, with one
fixed test certificate the user trusted once in their login keychain and removed afterwards. The browser page
(`tools/CaptureWindow`, `GET /safari`) walked the profiles by itself, opened one WebTransport session per
profile and posted PASS or FAIL to the control API.

## What the page recorded (the second, complete run)

| Profile | Server SETTINGS advertised | Safari result |
| --- | --- | --- |
| `all` | every draft codepoint plus the flow-control settings | FAIL: `WebTransportError`, `source=session` |
| `draft02` | `0xffd277`, `0x2b603742` | FAIL: `WebTransportError`, `source=session` |
| `draft07` | `0x33`, `0xc671706a` | **PASS: session established** |
| `draft13` | `0x33`, `0x14e9cd29` | FAIL: `WebTransportError`, `source=session` |
| `draft15` | `0x33`, `0x2c7cf000` | FAIL: `WebTransportError`, `source=session` |
| `draft17` | `0x33`, `0x20b8933b`, `0x2b61`, `0x2b64`, `0x2b65` | FAIL: `WebTransportError`, `source=session` |
| `none` | no WebTransport or datagram codepoint | FAIL: `WebTransportError`, `source=session` |
| `--settings 0xc671706a=1` | only `0xc671706a` | **PASS: session established** |
| `--settings 0x14e9cd29=1` | only `0x14e9cd29` | FAIL: `WebTransportError`, `source=session` |

An earlier first attempt showed `FAIL: WebTransportError` for the first row (`all`) and then a wrong "DONE: 8
passed, 1 failed" line. That line was a page bug combined with an operator mistake (the server's build folder
was deleted while the window was running, so profiles 2 to 9 could not start and the page counted them as
finished). The page was fixed and the run repeated; the first row's `WebTransportError` was real and is
reproduced in the second run (`all` fails).

## Capture files

`apple-safari-<profile>-1.json` exists for the seven FAILING profiles. For the two PASSING profiles
(`draft07`, `0xc671706a`) there is NO capture file: Safari kept its QUIC connection open after the session
closed, and the driver stopped the server before the connection ended, so the capture was never written. The
PASS results come from the page's report only. (Fixed afterwards in the driver: it now waits 28 seconds for a
browser run. A repeat of the two passing profiles is open.)

## What the captures show (the failing runs)

Safari's SETTINGS (identical in every run, one GREASE entry varies): `0x1`=16383, `0x7`=100, `0x33`=1,
`0x14e9cd29`=1, `0xc671706a`=1, `0x2b61`=8388608, `0x2b64`=100, `0x2b65`=100. It does not send the draft-02
codepoint `0x2b603742`, the draft-02 datagram codepoint `0xffd277`, `0x2c7cf000` or `0x20b8933b`. ALPN is `h3`.
No CONNECT arrived in any failing run: Safari opened its control stream, opened one bidirectional stream and
aborted it (stream error 268, connection error 256), so it rejected the server's SETTINGS before sending a
request. The QUIC version and datagram frames are not observable on this server stack.

## Second round (bisect, 2026-11-30 later the same day)

Eight profiles chosen to find which codepoints Safari tolerates next to `0xc671706a`. Results recorded by the
control API, final (labels `apple2-safari-<profile>`); every row has a real PASS or FAIL.

| Profile | Server SETTINGS advertised (besides the base `0x1`=0, `0x7`=0, `0x8`=1) | Safari result |
| --- | --- | --- |
| `d02+07` | `0xffd277`, `0x33`, `0x2b603742`, `0xc671706a` | **PASS** |
| `d07+13` | `0x33`, `0xc671706a`, `0x14e9cd29` | **PASS** |
| `d07+15` | `0x33`, `0xc671706a`, `0x2c7cf000` | **PASS** |
| `d07+17` | `0x33`, `0xc671706a`, `0x20b8933b`, `0x2b61`=1048576, `0x2b64`=100, `0x2b65`=100 | FAIL (`WebTransportError`, source=session) |
| `d13+flow` | `0x33`, `0x14e9cd29`, `0x2b61`, `0x2b64`, `0x2b65` | FAIL (same) |
| `d02+07+13` | `0xffd277`, `0x33`, `0x2b603742`, `0xc671706a`, `0x14e9cd29` | **PASS** |
| `d07` | `0x33`, `0xc671706a` | **PASS** (repeat of round one) |
| `d07only` | `0xc671706a` | **PASS** (repeat of round one; no capture file was written) |

Capture files: `apple2-safari-<profile>-1.json` for the first seven (the eighth, `d07only`, has none). The
passing captures hold Safari's CONNECT request: `:method CONNECT`, `:scheme https`, `:authority <host:port>`,
`:path /capture`, `:protocol webtransport`, `origin <page origin>`, and `wt-available-protocols` with an empty
value; no `sec-webtransport-http3-draft02` header. After the session each QUIC connection stayed open until the
idle timeout (control stream error "connection timed out from inactivity"). A WebTransport bidirectional stream
(signal `0x41`) was seen on the connection.

What breaks Safari: the only element common to both failing profiles and absent from every passing profile is
the set of flow-control settings `0x2b61`, `0x2b64`, `0x2b65` (`d07+17` has them with `0x20b8933b`; `d13+flow`
has them without it). So advertising those three is sufficient to make Safari refuse. Whether `0x20b8933b`
alone is accepted is not tested. `0x14e9cd29` and `0x2c7cf000` are tolerated next to `0xc671706a`.
