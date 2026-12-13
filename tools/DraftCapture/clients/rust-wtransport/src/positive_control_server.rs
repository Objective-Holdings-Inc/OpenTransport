// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
//! Positive control: a WebTransport server on a stack that advertises QUIC datagrams.
//!
//! It exists to separate "the client refused the session because of the HTTP/3 settings" from "the
//! client refused it because the QUIC layer lacks datagram support". It prints the request header
//! fields of every session request it receives and accepts the session.
//!
//! Usage: positive-control-server <ready-file>
//! The ready file receives one line, "<udp-port> <certificate-sha256-hex>".

use std::error::Error;
use std::sync::Arc;
use std::time::Duration;

use tokio::sync::Notify;
use wtransport::endpoint::IncomingSession;
use wtransport::tls::Sha256Digest;
use wtransport::{Endpoint, Identity, ServerConfig};

fn to_hex(digest: &Sha256Digest) -> String {
    digest
        .as_ref()
        .iter()
        .map(|byte| format!("{byte:02x}"))
        .collect()
}

async fn serve(
    incoming: IncomingSession,
    done: Arc<Notify>,
) -> Result<(), Box<dyn Error + Send + Sync>> {
    let request = incoming.await?;
    let mut fields: Vec<_> = request.headers().iter().collect();
    fields.sort();
    for (name, value) in fields {
        println!("request-header {name}: {value}");
    }
    println!("request-path {}", request.path());
    let connection = request.accept().await?;
    println!("session accepted");

    if let Ok((_send, mut recv)) = connection.accept_bi().await {
        let mut buffer = [0u8; 64];
        if let Ok(Some(read)) = recv.read(&mut buffer).await {
            println!(
                "bidi stream first bytes: {}",
                String::from_utf8_lossy(&buffer[..read])
            );
        }
    }
    println!("max datagram size: {:?}", connection.max_datagram_size());
    let closed = connection.closed().await;
    println!("session closed: {closed:?}");
    done.notify_one();
    Ok(())
}

#[tokio::main]
async fn main() -> Result<(), Box<dyn Error>> {
    let ready_file = std::env::args()
        .nth(1)
        .ok_or("missing ready-file argument")?;

    let identity = Identity::self_signed_builder()
        .subject_alt_names(["localhost", "127.0.0.1", "::1"])
        .from_now_utc()
        .validity_days(13)
        .build()?;
    let hash = identity.certificate_chain().as_slice()[0].hash();
    let config = ServerConfig::builder()
        .with_bind_default(0)
        .with_identity(identity)
        .build();
    let endpoint = Endpoint::server(config)?;
    let port = endpoint.local_addr()?.port();
    std::fs::write(&ready_file, format!("{port} {}\n", to_hex(&hash)))?;

    let done = Arc::new(Notify::new());
    let accept_loop = {
        let done = Arc::clone(&done);
        async move {
            loop {
                let incoming = endpoint.accept().await;
                let done = Arc::clone(&done);
                tokio::spawn(async move {
                    if let Err(error) = serve(incoming, done).await {
                        println!("connection ended: {error}");
                    }
                });
            }
        }
    };
    tokio::select! {
        () = accept_loop => {}
        () = done.notified() => {}
        () = tokio::time::sleep(Duration::from_secs(40)) => println!("timed out waiting for a session"),
    }
    Ok(())
}
