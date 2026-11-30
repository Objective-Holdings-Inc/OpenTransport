# OpenTransport protocol (outline)

Status: outline. Each section becomes normative text (MUST / SHOULD) with a conformance
scenario id per MUST. The sources are the existing library documents; text lands with the
spec-writing slice.

1. Transports and selection (WebTransport first, WebSocket fallback, REST projection)
2. Frame (magic, version, kind, stream id, pattern, body, limits, terminal frame)
3. Codecs and media types
4. Wire forms (decimal, GUID, dates, ints, enums, bytes, strings, nullables)
5. Operation shapes (unary, server-stream, client-stream, duplex, push, datagram)
6. Hubs (server interface, client binding, one client stream per connection)
7. REST projection (hub = root path, operation = sub path, literals for non-hubs)
8. Errors (RFC 9457 problem details on every transport)
9. Record hubs (abstract record with a Guid id, bidirectional streamed updates)
10. Authentication, sessions, revocation
11. Cancellation and deadlines
12. Limits and fairness
13. Catalog (OpenTransportApi 1.0)
14. Version negotiation (wire, catalog, WebTransport draft)

See `draft-matrix.md` for the WebTransport-over-HTTP/3 draft capability table.
