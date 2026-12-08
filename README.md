# OpenTransport

OpenTransport is a language-neutral RPC and realtime transport: one connection per client per
service carries unary calls, streams, duplex streams and server-to-client hub calls over
**WebTransport (HTTP/3) first, WebSocket as the fallback, and REST** as a projection. This
repository is the contract every implementation follows.

Status: **pre-release**. The source is public under the MIT license; no package is published yet. Packages are published by the release process in [docs/release.md of OpenTransport.NET](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/blob/main/docs/release.md).

## What lives here

| Path | What |
| --- | --- |
| `spec/` | the protocol specification (transports, frames, codecs, wire forms, hubs, REST projection, record hubs, auth, errors, limits) and the WebTransport draft matrix |
| `catalog/` | the OpenTransportApi catalog specification, JSON Schema and examples |
| `vectors/` | golden wire vectors (bytes and values) and refusal vectors every codec must pass |
| `conformance/` | scenario files, recorded peer handshakes (`captures/`) and the cross-language runner |
| `src/OpenTransport.Validation` | packable, WASM-safe validator for catalogs, OpenAPI 3.2 and merged documents |
| `src/OpenTransport.Validation.Testing` | `SpecAssert` and the `OpenTransportValidateSpec` MSBuild target |
| `tools/` | CatalogCheck (thin console), ValidatorWeb (static Blazor WASM host), draft capture and other evidence tools |
| `docs/validation.md` | how adopters embed the validator in tests and in a build |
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
