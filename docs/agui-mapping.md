# AG-UI over OpenTransport sessions (informative)

This page documents how the [AG-UI 1.0 protocol](https://github.com/ag-ui-protocol/ag-ui) maps onto an
OpenTransport session operation. It introduces no new wire frame, slot kind, limit or catalog entry.

## Operation shape

Declare one session-only `server-stream` operation inside a hub (OT-CAT-061). Both its request and its
streamed response items carry the OpenTransport `json` kind (OT-WIRE-540 to OT-WIRE-542).

AG-UI messages do **not** use generated OpenTransport contract types: AG-UI omits optional fields
that have no value, whereas OpenTransport objects write every member with `null` (OT-WIRE-551), and
AG-UI discriminates unions with `type` rather than `$type`.

## Binding contract

| AG-UI 1.0 requirement | OpenTransport session mapping |
| --- | --- |
| One `RunAgentInput` delivered before any events | The single request `MESSAGE`, read to `END` before the handler starts |
| Ordered, complete delivery of events | One session stream; one AG-UI event JSON object per `MESSAGE` |
| Clean end distinguishable from truncation | `END`, versus a stream reset, a `PROBLEM` frame or connection loss |
| Rejected input reported outside the stream | `PROBLEM` 400 (or 422) before the first event; the agent does not start |
| One event object per JSON frame | One `json` value per `MESSAGE` |
| No resumption; re-running is a new run | Nothing resumes (OT-SES-960) |

- Cancelling a run resets the stream with `cancel`.
- A run continues across a credential refresh while the refreshed principal still passes the operation's role
  gate (OT-SES-253). If it does not, the stream ends with `PROBLEM` 403, or a reset (OT-SES-259).
- A truncated stream has no outcome; a consumer must not synthesize `RUN_FINISHED` for a reset, a
  `PROBLEM` frame, connection loss or a stream that ends without a terminal event.
- A failure reported by the agent inside a run travels as the agent's `RUN_ERROR` event. An unhandled
  handler exception travels as `PROBLEM` 500.

## Strictness layers

Two layers stay separate:

1. **Wire layer (strict).** OpenTransport validates the exact bytes of every `json` value on both
   JSON and MessagePack (OT-WIRE-540 to OT-WIRE-542): no whitespace outside strings, unique keys sorted
   by UTF-8 bytes, finite numbers only, integers in `int64`, no integral doubles, no whole numbers
   outside `int64`, and nesting depth at most 64.
2. **Protocol layer (open).** AG-UI requires readers to tolerate unknown event types (skipping them
   in a stream) and unknown fields on known objects. The AG-UI adapter enforces wire strictness at
   layer 1 and leaves protocol openness to layer 2.

## Value constraints of the `json` kind

When arbitrary AG-UI payloads pass through an OpenTransport `json` slot:

- Object keys are sorted by UTF-8 bytes (equivalent JSON).
- Numbers are `int64` integers or finite non-integer `binary64` values; whole numbers outside `int64`
  (such as `1e+21` or `9223372036854775808`) are refused, never rounded or dropped.
- The AG-UI adapter turns an integral input such as `1.0` into the integer `1` before passing it to
  OpenTransport: the writer refuses integral `binary64` values (OT-WIRE-542), and readers refuse `1.0` on
  the wire (OT-WIRE-541).
- Nesting is limited to 64 levels (OT-WIRE-600).

## Operational limits

- **4 MiB per message.** AG-UI sends the full conversation history with each run, including inline
  media. A longer input is refused with `PROBLEM` 413. Send media by URL or provider file handle.
- **Session-only hub operation.** Outside a hub, a `server-stream` operation must also list `rest`
  (OT-CAT-061). OpenTransport's REST stream is not Server-Sent Events, which AG-UI requires for HTTP
  bindings. Applications needing standard AG-UI over HTTP host an SSE endpoint separately.
- **No live audio stream.** AG-UI defines no live audio stream; voice uses a separate duplex operation
  alongside the AG-UI run.

## Shared vectors

`vectors/agui-wire-vectors.json` holds 141 golden cases: the 135 valid fixtures from the AG-UI 1.0
specification (commit `3cd41f922185583e56930bae48e1f56b68e21747`, MIT licence; see
`THIRD-PARTY-NOTICES.md`) paired with their canonical OpenTransport JSON text and MessagePack bytes,
six adapter cases (one that a whole JSON number written with a fraction above 2^53 stays exact as
`int64`, and five covering optional AG-UI 1.0 event members absent from the upstream fixtures:
`TEXT_MESSAGE_START.name`, `TEXT_MESSAGE_CHUNK.name`, `RUN_STARTED.protocolVersion`,
`SUBAGENT_FINISHED.result` and `SUBAGENT_ERROR.code`), and 18 refusal cases for values that the
`json` kind refuses.
