# Glossary

- **Service**: a deployable that exposes hubs and operations under a mount.
- **Mount**: the path where a service listens for sessions (`<mount>` for WebTransport,
  `<mount>-ws` for the WebSocket fallback).
- **Hub**: a group of operations that lives as long as one client connection.
- **Operation**: one callable thing: unary, server-stream, client-stream, duplex, `file-download`,
  `file-upload`, push, datagram.
- **Frame**: the unit on the wire: magic, version, kind, stream id, pattern, body.
- **Catalog**: the OpenTransportApi document that describes services, hubs, operations and types.
- **Record hub**: a hub over an abstract record with a Guid id, streaming updates both ways.
- **Draft**: a revision of the IETF WebTransport-over-HTTP/3 specification a peer speaks.
- **Capture**: a recorded real handshake from a real client, kept as evidence.
- **Vector**: a golden example (bytes and value) a codec must reproduce, or refuse.
