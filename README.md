# OpenTransport

OpenTransport is a language-neutral RPC and realtime transport: one connection per client per
service carries unary calls, streams, duplex streams and server-to-client hub calls over
**WebTransport (HTTP/3) first, WebSocket as the fallback, and REST** as a projection. This
repository is the contract every implementation follows.

Status: **pre-release**. The source is available under the [Objective Holdings Source-Available License 1.0](LICENSE.md) (see [License](#license)); no package is published yet. Packages are published by the release process in [docs/release.md of OpenTransport.NET](https://github.com/Objective-Holdings-Inc/OpenTransport.NET/blob/main/docs/release.md).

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

## License

`OpenTransport` is **source-available** under the
[Objective Holdings Source-Available License 1.0](LICENSE.md) (`LicenseRef-Objective-Holdings-SAL-1.0`). It is not open
source.

- **Free to use** as a dependency of your own product or service, for individuals and for organizations whose group
  (the organization plus every company it controls, is controlled by, or shares control with), in its last completed
  fiscal year, had gross revenue of US$30 million or less **and** raised US$30 million or less in equity or debt
  financing.
- **Commercial license required** if either figure is above US$30 million. You have 90 days after the end of the fiscal
  year in which you crossed it. Contact `licensing@<DOMAIN — PLACEHOLDER, James to fill>`.
- **No forks, ports or competing libraries**, for anyone, except a temporary fork used only to send us a pull request.
- **Contributions welcome** under our [Contributor License Agreement](CLA.md). See [CONTRIBUTING.md](CONTRIBUTING.md).

This summary is not the license. [LICENSE.md](LICENSE.md) is the binding text.

Versions published before `<EFFECTIVE DATE — PLACEHOLDER, James to fill>` (up to commit `fe97ba5eee150922a9f88d2b559e91f0bfffde26`) were released under the MIT License and remain
under it, for those versions only.

### The specification is free to implement

The OpenTransport **specification** (the text and data files in `spec/`, `catalog/`, `vectors/`,
`conformance/scenarios/`, `conformance/captures/` and `conformance/catalog/`) is licensed separately under the
[Objective Holdings Specification License 1.0](SPEC-LICENSE.md) (`LicenseRef-Objective-Holdings-Spec-1.0`). Anyone may
build their own implementation, in any language and under any license, for free, with no revenue or funding test. Credit
the specification, do not claim our endorsement, and call an implementation "compatible with OpenTransport `<version>`"
only if it implements every mandatory requirement of that version and passes its published conformance vectors. Do not
use "OpenTransport" in your product or package name.

The specification license gives **no right to our code**. The validators, tools and reference implementations (`src/`,
`tools/`, `Scripts/`, the conformance runner, and the `OpenTransport.NET`, `OpenTransport.Dart` and
`OpenTransport.Quic` repositories) stay under the source-available license above, so write your implementation from the
specification, not from our code.
