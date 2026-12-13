<!--
  Copyright (c) 2026 Objective Holdings Inc.
  SPDX-License-Identifier: LicenseRef-Objective-Holdings-Spec-1.0
  OpenTransport Specification. Free to implement under SPEC-LICENSE.md; grants no right to our code.
-->
<!-- markdownlint-disable MD013 -->

# Apple-host captures (macOS), 2026-11-30

Captured from a Mac against the DraftCapture server on a Linux host (`10.99.0.99`, QUIC UDP 4443, one fixed
certificate for the whole window, clients pinned the certificate SHA-256, nothing added to any keychain).
Safari was **not** run in this set.

## Versions

| Part | Version |
| --- | --- |
| macOS | 27.2.1 (build 26B131), Apple silicon |
| Dart / Flutter | Dart 3.14.0, Flutter 3.50.1 |
| Rust client | `wtransport` 0.7.2 (`tools/DraftCapture/clients/rust-wtransport`), built with rustup stable |
| Dart client | `open_transport` 0.1.0 (the Dart package; native core on `quinn` 0.11.12 over FFI) |
| Safari | 27.2 is installed; not run here |
| Apple Network.framework client | none exists in the README, so none was captured |

The `clientVersion` field inside the capture files says `see-client-capture`; use this table.

## Runs

For each client the server ran 9 profiles in turn: `all`, `draft02`, `draft07`, `draft13`, `draft15`, `draft17`,
`none`, `--settings 0xc671706a=1`, `--settings 0x14e9cd29=1`. File `<label>-<n>.json` is the capture;
`<label>-ready.json` holds the run's ports and certificate hashes.

| Label | Connected | Notes |
| --- | --- | --- |
| mac-rust-all, -draft02, -draft07, -draft13, -draft15, -draft17, -none, -0xc671706a, -0x14e9cd29 | yes, 9 of 9 | `wtransport` 0.7.2 ignores the server settings, as the runbook predicted. Peer SETTINGS in every run: `0x1=0`, `0x7=0`, `0x8=1`, `0x33=1`, `0x2b603742=1`, `0xc671706a=1`. CONNECT has `:protocol webtransport`, no `sec-webtransport-http3-draft02`. Connection ends with application error 0x7. |
| mac-dart-all, mac-dart-draft02 | yes | `open_transport` 0.1.0 sends peer SETTINGS `0x1=0`, `0x7=0`, `0x8=1`, `0x33=1`, `0xffd277=1`, `0x2b603742=1` and CONNECT with `:protocol webtransport` plus `sec-webtransport-http3-draft02: 1`. The server answered 200 with the draft-02 response header. Connection ends with application error 0x100. |
| mac-dart-draft07, -draft13, -draft15, -draft17, -none, -0xc671706a, -0x14e9cd29 | **no, refused by the client** | No CONNECT reached the server, so there is no capture. The exact client error in each run: `WebTransportException: the server's HTTP/3 SETTINGS do not enable WebTransport`. The two profiles that connected (`all`, `draft02`) send the draft-02 enable codepoint `0x2b603742`; the seven that were refused are, by this evidence, the runs where the client saw no setting it accepts (inferred from which runs connected, not read from the client source; the server SETTINGS each profile sends are in `DraftCapture --list-profiles`, and no capture exists for these runs). |

## Not covered

- Safari on macOS (needs the certificate trusted in a keychain by a person, left for a later window).
- QUIC version and QUIC datagram frames: the server cannot observe them (see the DraftCapture README).
- Apple Network.framework or other Apple-native WebTransport clients: none to build.
