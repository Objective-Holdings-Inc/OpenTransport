# DraftCapture

A QUIC and HTTP/3 server that records what a WebTransport client sends, so the draft each client
speaks is backed by evidence (`conformance/captures/`) and not by third-party text. The result feeds
`spec/draft-matrix.md`.

For every QUIC connection it accepts, the server:

1. opens its own HTTP/3 control stream and sends a SETTINGS frame built from a profile (all draft
   codepoints, one draft's codepoints, none, or a list given on the command line);
2. reads the peer's control stream and records every SETTINGS id/value pair, unknown ids included,
   plus the raw payload bytes;
3. reads the first request stream, decodes the QPACK field section (static table, literals and
   Huffman; the server advertises a dynamic table capacity of 0) and records the header fields plus
   the raw section bytes;
4. answers an extended CONNECT with `200` (so the client sees an established session), optionally
   with the draft-02 response header and a `wt-protocol` choice;
5. records the stream types it sees (control, QPACK, WebTransport unidirectional `0x54`,
   bidirectional signal `0x41`), the first bytes of every WebTransport stream, and the capsule types
   sent on the request stream;
6. writes one JSON file per connection, `<label>-<n>.json`.

It also serves a small page (`/`) that opens a WebTransport session from a browser, writes on a
bidirectional and a unidirectional stream, tries a datagram, closes, and posts a report to `/report`.
The report is stored in the capture of the connection that carried the request.

## Build and run

```text
dotnet build tools/DraftCapture/DraftCapture.csproj
dotnet tools/DraftCapture/bin/Debug/net11.0/DraftCapture.dll --list-profiles
dotnet tools/DraftCapture/bin/Debug/net11.0/DraftCapture.dll \
  --label chrome-draft02 --client-version 158.0.8127.88 --profile draft02 \
  --out captures --ready-file ready.json --exit-after-report
```

Needs `libmsquic` 2.x (the `libmsquic.so.2` soname on Linux). Ports are chosen by the operating
system unless `--quic-port` or `--http-port` is given; the chosen ports, the certificate hashes and the
public certificate path are written to the ready file.

| Option | Meaning |
| --- | --- |
| `--label`, `--client-version` | names the run; goes into `clientLabel`, `clientVersion` and the file name |
| `--profile <name>` | `all` (default), `draft02`, `draft02-rfc9297`, `draft07`, `draft13`, `draft15`, `draft17`, `none` |
| `--settings 0x2b603742=1,0x33=1` | replaces the profile with an explicit list |
| `--no-base` | omit the base settings (QPACK capacity 0, blocked streams 0, extended CONNECT 1) |
| `--wt-max-sessions`, `--wt-initial-max-streams`, `--wt-initial-max-data` | values used by the profiles that carry them |
| `--no-quic-datagrams` | do not advertise the QUIC `max_datagram_frame_size` transport parameter |
| `--no-draft02-response-header`, `--no-echo-wt-protocol` | turn off the response header and `wt-protocol` choice |
| `--exit-after-report`, `--exit-after-connections <n>`, `--max-seconds <s>`, `--linger-seconds <s>` | when to stop |
| `--san <dns-or-ip>` (repeatable), `--quic-port`, `--http-port`, `--page-address`, `--page-https` | for clients on another machine |
| `--out`, `--ready-file` | where captures and the ready file go |

The certificate is a throwaway ECDSA P-256 certificate valid for 13 days, generated on every run, so
a browser can trust it through `serverCertificateHashes` or `--ignore-certificate-errors-spki-list`.
Only the public certificate is written out.

### Isolation: two checkouts on one machine

- **Ports.** Every port defaults to 0, the operating system picks it, and the tool prints and writes
  what it bound (the ready file, and the `quic-udp=` and `page-tcp=` console line). A port flag pins a
  port for a person who needs a stable one. The ready file is renamed into place, so a reader that sees
  it sees all of it. The tool deletes an earlier ready file at the same path when it starts, so a file
  that exists is always from this run.
- **Certificate identity.** The subject and the first name are `ot-capture-<guid>.invalid`, new in every
  run, so two runs never present the same identity or the same hash. The certificate also lists
  `localhost`, `127.0.0.1`, `::1` and every `--san` value, because a browser page on the same machine
  connects to a loopback name. The tool prints the subject and the names the certificate holds. A
  loopback subject name is acceptable only on a self-signed development certificate with these
  properties: generated per run, never a committed file, and trusted by its SHA-256, not by name.
- **Paths.** The certificate files (`capture-cert.pem`, `capture-cert.key`) go into the directory given
  to `--write-cert`, and captures into `--out`. Nothing is written to a machine-wide location. Give each
  run its own directories; two runs that share one overwrite each other's files.
- **Capture window.** `tools/CaptureWindow` follows the same rule: its QUIC, page and control ports
  default to 0. The control address is printed at start (`control <uri>/window`), `/window` lists every
  run with the ports it bound, and `/current` gives the ports and URL of the run that is ready.
  The capture ports change from run to run: a client reads them from `/current` for each run.
- **Trust model of the capture window.** The window is for a network of machines you control. Every endpoint of
  its control API answers anyone who can reach the address, with no token. The capture ports are open to the
  same address by design, because the client under test has to connect to them. A peer that connects to one
  is recorded with its `remoteEndPoint`, and a native client is run with `--exit-after-connections 1`, so a
  peer that connects first can be the only capture of a run and the client under test is never recorded;
  `POST /report` on the page attaches a client report that carries no source address. A token on the control
  API would therefore not make a capture trustworthy on a network you do not control: do not run a window on
  a shared or untrusted network, and treat a capture recorded on one as evidence of nothing.
  `POST /done/{label}` ends a run that is running, once, and answers 409 to any other call; the control API
  reads at most 64 KiB of any request body and keeps the first 200 characters of the result, and the capture
  page server reads at most 1 MiB. `--address` is one address of this machine: the tool refuses loopback, the
  wildcard addresses (`0.0.0.0` and `::`, also written as `::ffff:0.0.0.0` or with a scope such as `::%1`),
  the limited broadcast address `255.255.255.255` and multicast; the socket refuses an address the machine
  does not own, so the window listens only where you said. `/cert.pem` serves the certificate
  alone, never a key, even when `--cert` names a file that holds both.
- **Recorded evidence is not rewritten.** The captures under `conformance/captures/` name the ports
  (for example 4443) and the host their runs used. They are evidence of those runs, not a default of
  any tool.

## Capturing a client

Browser, same machine (the page URL needs the QUIC port and the certificate hash from the ready file):

```text
http://127.0.0.1:<httpPort>/?wt=https%3A%2F%2F127.0.0.1%3A<quicPort>%2Fcapture&hash=<certSha256Base64, URL-encoded>
```

- Chrome: `google-chrome --headless=new --no-sandbox --user-data-dir=<empty dir> <url>`. The
  `--no-sandbox` flag was needed because the capture host runs with `no_new_privs`. The alternative
  documented way is `--ignore-certificate-errors-spki-list=<spkiSha256Base64>
  --origin-to-force-quic-on=127.0.0.1:<quicPort>` with the page URL without `hash`.
- Firefox: the installed package is a snap whose launcher cannot start under `no_new_privs`; the
  capture ran the binary inside the snap directly:
  `MOZ_HEADLESS=1 <snap firefox dir>/firefox -profile <empty dir> -no-remote -headless <url>`.
  Firefox honours `serverCertificateHashes`.
- Add `&protocols=a,b` to the page URL to send `WT-Available-Protocols`.
- Stop the browser by its process id after the server exits (`--exit-after-report`).

Native clients: `tools/DraftCapture/clients/rust-wtransport` builds a client on the `wtransport` crate
(pinned to 0.7.2) that connects to a URL and trusts a certificate hash:

```text
cargo build --manifest-path tools/DraftCapture/clients/rust-wtransport/Cargo.toml
target/debug/wtransport-capture-client https://127.0.0.1:<quicPort>/capture <certSha256Hex>
```

The same crate builds `positive-control-server`, a WebTransport server on a different QUIC stack that
advertises QUIC datagrams. It separates "the client refused the HTTP/3 settings" from "the client
refused the QUIC layer".

## What this server cannot see

- The negotiated QUIC version: System.Net.Quic does not expose it, so `quicVersion` is null. The
  ALPN is `h3` for every client, and that does not tell version 1 from version 2.
- QUIC datagram frames: System.Net.Quic has no datagram surface. The server can advertise datagram
  support (Linux only, through the msquic C API, see `MsQuicDatagrams.cs`) but cannot count what
  arrives, so `datagramsSeen` is always 0.
- The `reset_stream_at` transport parameter that draft-17 requires is not advertised, and the
  server cannot observe whether a client sends it.

## Runbook: clients that need the Mac host

None of these were captured; they need a Mac (or an iPhone). The capture server runs on a Linux
host that the Mac can reach (System.Net.Quic is not supported on macOS, so the server does not run
there).

Prepare the server host:

1. Leave the ports at 0 and read the bound ones from the ready file, or pick two free ports and open
   them (UDP for QUIC, TCP for the page) when the Mac needs a stable address.
2. Start the server with the host's name or LAN address in the certificate and a fixed page address:
   `--san <host-name-or-ip> --quic-port <udp> --http-port <tcp> --page-address 0.0.0.0 --page-https`
   `--label <client> --client-version <version> --exit-after-report`.
3. Copy the public certificate (`certPemPath` in the ready file) to the Mac.

Safari on macOS and Safari on iOS (the Safari line):

1. Trust the certificate: macOS `security add-trusted-cert -d -r trustRoot -k <keychain> <pem>`, or
   Keychain Access, set to Always Trust. On iOS, install the profile and enable it under Settings,
   General, About, Certificate Trust Settings. The certificate expires after 13 days; regenerate it
   by restarting the server.
2. Open `https://<host>:<tcp>/?wt=https%3A%2F%2F<host>%3A<udp>%2Fcapture` in Safari. Safari 26.4 is reported
   to be the first release with WebTransport; record the exact Safari and OS version (About Safari).
3. Run the sequence once per profile: `all`, `draft02`, `draft07`, `draft13`, `draft15`, `draft17`,
   `none`, then `--settings 0xc671706a=1` (the codepoint Safari is said to need), `--settings
   0x14e9cd29=1`. The matrix needs, for each run, whether a CONNECT arrived and whether the page
   became ready.
4. Record in the report for each Safari run: peer SETTINGS (ids and values), every request header
   (does it send `sec-webtransport-http3-draft02`? which `:protocol`?), whether it sent
   `WT-Available-Protocols`, whether the session needed QUIC datagrams, and what the page reported.
5. To check the Safari quirks listed in `spec/draft-matrix.md` as "to verify": close the session
   from the server after a `WT_CLOSE_SESSION` capsule and watch whether the next frame crashes
   Safari's network process (needs a server mode that writes a frame after the capsule; not built).

Dart and Apple native clients (the OpenTransport Dart client and anything built on the Apple
networking stack):

1. Build the client for the Mac, point it at `https://<host>:<udp>/capture`, and give it the
   certificate hash from the ready file (`certSha256Hex`), or install the PEM.
2. Run it once per profile exactly as for Safari. A client that ignores the server settings (as
   `wtransport` 0.7.2 does) connects in every profile; record that.
3. Record the same fields as for Safari, plus the library versions (crate or framework version).

After a run, copy `<label>-<n>.json` to `conformance/captures/` and add the client to the tables in
`spec/draft-matrix.md`, marking each cell captured.
