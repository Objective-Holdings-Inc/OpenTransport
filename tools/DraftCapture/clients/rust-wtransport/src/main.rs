// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
//! Minimal WebTransport client used only to record what the `wtransport` crate sends.
//!
//! Usage: wtransport-capture-client <https-url> <server-certificate-sha256-hex>
//! The certificate is trusted by hash only, the same way a browser's serverCertificateHashes works.

use std::error::Error;
use std::time::Duration;

use wtransport::tls::Sha256Digest;
use wtransport::{ClientConfig, Endpoint, VarInt};

fn parse_hash(hex: &str) -> Result<Sha256Digest, Box<dyn Error>> {
    if hex.len() != 64 {
        return Err(format!(
            "certificate hash must be 64 hex characters, got {}",
            hex.len()
        )
        .into());
    }
    let mut bytes = [0u8; 32];
    for (index, byte) in bytes.iter_mut().enumerate() {
        *byte = u8::from_str_radix(&hex[index * 2..index * 2 + 2], 16)?;
    }
    Ok(Sha256Digest::new(bytes))
}

#[tokio::main]
async fn main() -> Result<(), Box<dyn Error>> {
    let mut args = std::env::args().skip(1);
    let url = args.next().ok_or("missing url argument")?;
    let hash = parse_hash(&args.next().ok_or("missing certificate hash argument")?)?;

    let config = ClientConfig::builder()
        .with_bind_default()
        .with_server_certificate_hashes([hash])
        .build();
    let endpoint = Endpoint::client(config)?;

    println!("connecting to {url}");
    let connection = endpoint.connect(url).await?;
    println!("session established");

    let (mut send, _recv) = connection.open_bi().await?.await?;
    send.write_all(b"bidi-hello").await?;
    send.finish().await?;
    println!("bidirectional stream written");

    let mut uni = connection.open_uni().await?.await?;
    uni.write_all(b"uni-hello").await?;
    uni.finish().await?;
    println!("unidirectional stream written");

    match connection.send_datagram(b"datagram-hello") {
        Ok(()) => println!("datagram queued"),
        Err(error) => println!("datagram refused: {error}"),
    }
    println!("max datagram size: {:?}", connection.max_datagram_size());

    tokio::time::sleep(Duration::from_millis(500)).await;
    connection.close(VarInt::from_u32(7), b"capture complete");
    connection.closed().await;
    println!("closed");
    Ok(())
}
