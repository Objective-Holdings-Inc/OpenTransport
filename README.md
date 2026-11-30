# OpenTransport

OpenTransport is a language-neutral RPC and realtime transport: one connection per client per
service carries unary calls, streams, duplex streams and server-to-client hub calls over
**WebTransport (HTTP/3) first, WebSocket as the fallback, and REST** as a projection. This
repository is the contract every implementation follows.

Status: **pre-alpha, private**. Nothing is published.

## What lives here

| Path | What |
| --- | --- |
| `spec/` | the protocol specification (transports, frames, codecs, wire forms, hubs, REST projection, record hubs, auth, errors, limits) and the WebTransport draft matrix |
| `catalog/` | the OpenTransportApi catalog specification, JSON Schema and examples |
| `vectors/` | golden wire vectors (bytes and values) and refusal vectors every codec must pass |
| `conformance/` | scenario files, recorded peer handshakes (`captures/`) and the cross-language runner |
| `tools/` | tools used to produce evidence (such as the draft capture server) |
| `docs/adr/` | decisions shared by every language repo |
| `DESIGN-LOCK.md` | decisions that change only with the owner's say-so |

## Implementations

| Repo | Language | State |
| --- | --- | --- |
| `OpenTransport.Quic` | .NET QUIC with datagrams | in progress |
| `OpenTransport.NET` | .NET server, client, generators | not started |
| `OpenTransport.Dart` | Dart and Flutter client, generator | not started |
| TypeScript, Java, Rust | provisioned: the spec and catalog are language-neutral; no code yet | reserved |

Licence: MIT.
