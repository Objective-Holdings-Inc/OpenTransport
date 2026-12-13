// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace DraftCapture.Tests;

internal sealed class QpackDecoderTests
{
    private static Dictionary<string, string> Decode(string hex) =>
        QpackDecoder.Decode(Convert.FromHexString(hex)).ToDictionary(f => f.Name, f => f.Value);

    // RFC 9204 appendix B.1: a static name reference with a literal value.
    [Test]
    public async Task DecodesTheRfc9204StaticNameReferenceExample()
    {
        var fields = QpackDecoder.Decode(Convert.FromHexString("0000510b2f696e6465782e68746d6c"));

        await Assert.That(fields.Count).IsEqualTo(1);
        await Assert.That(fields[0]).IsEqualTo(new HeaderField(":path", "/index.html"));
    }

    [Test]
    public async Task DecodesStaticIndexedFields()
    {
        // 0xd1 is the static entry :method GET (17), 0xd7 is :scheme https (23).
        var fields = QpackDecoder.Decode(Convert.FromHexString("0000d1d7"));

        await Assert
            .That(fields.Select(f => (f.Name, f.Value)).ToArray())
            .IsEquivalentTo(new[] { (":method", "GET"), (":scheme", "https") });
    }

    // RFC 7541 appendix C.4 and C.6 Huffman strings.
    [Test]
    [Arguments("f1e3c2e5f23a6ba0ab90f4ff", "www.example.com")]
    [Arguments("a8eb10649cbf", "no-cache")]
    [Arguments("25a849e95ba97d7f", "custom-key")]
    [Arguments("25a849e95bb8e8b4bf", "custom-value")]
    public async Task DecodesTheRfc7541HuffmanExamples(string hex, string expected)
    {
        var decoded = Huffman.Decode(Convert.FromHexString(hex));

        await Assert.That(Encoding.ASCII.GetString(decoded)).IsEqualTo(expected);
    }

    [Test]
    public async Task DecodesTheChromeConnectRequest()
    {
        var headers = Decode(CapturedVectors.CHROME_FIELD_SECTION);

        await Assert.That(headers[":method"]).IsEqualTo("CONNECT");
        await Assert.That(headers[":scheme"]).IsEqualTo("https");
        await Assert.That(headers[":protocol"]).IsEqualTo("webtransport");
        await Assert.That(headers[":path"]).IsEqualTo("/capture");
        await Assert.That(headers[":authority"]).IsEqualTo("127.0.0.1:46201");
        await Assert.That(headers["sec-webtransport-http3-draft02"]).IsEqualTo("1");
        await Assert.That(headers["origin"]).IsEqualTo("http://127.0.0.1:40605");
    }

    [Test]
    public async Task DecodesTheChromeRequestThatOffersProtocols()
    {
        var headers = Decode(CapturedVectors.CHROME_PROTOCOLS_FIELD_SECTION);

        await Assert.That(headers["wt-available-protocols"]).IsEqualTo("\"proto-a\", \"proto-b\"");
        await Assert.That(headers["sec-webtransport-http3-draft02"]).IsEqualTo("1");
    }

    [Test]
    public async Task DecodesTheFirefoxConnectRequest()
    {
        var headers = Decode(CapturedVectors.FIREFOX_FIELD_SECTION);

        await Assert.That(headers[":method"]).IsEqualTo("CONNECT");
        await Assert.That(headers[":protocol"]).IsEqualTo("webtransport");
        await Assert.That(headers["sec-webtransport-http3-draft02"]).IsEqualTo("1");
        await Assert.That(headers["sec-fetch-dest"]).IsEqualTo("webtransport");
        await Assert.That(headers["user-agent"]).Contains("Firefox/161.0");
    }

    [Test]
    public async Task DecodesTheWtransportConnectRequestWhichLacksTheDraftHeader()
    {
        var headers = Decode(CapturedVectors.WTRANSPORT_FIELD_SECTION);

        await Assert.That(headers[":method"]).IsEqualTo("CONNECT");
        await Assert.That(headers[":protocol"]).IsEqualTo("webtransport");
        await Assert.That(headers.ContainsKey("sec-webtransport-http3-draft02")).IsFalse();
    }

    [Test]
    public async Task RefusesAFieldSectionThatNeedsTheDynamicTable()
    {
        // Required Insert Count 1.
        await Assert
            .That(() => QpackDecoder.Decode(Convert.FromHexString("0100c0")))
            .Throws<InvalidDataException>();
    }

    [Test]
    public async Task RefusesADynamicTableReferenceAndAPostBaseReference()
    {
        // 0x81 is an indexed field line with T=0 (dynamic); 0x10 is an indexed post-base line.
        await Assert
            .That(() => QpackDecoder.Decode(Convert.FromHexString("000081")))
            .Throws<InvalidDataException>();
        await Assert
            .That(() => QpackDecoder.Decode(Convert.FromHexString("000010")))
            .Throws<InvalidDataException>();
    }

    [Test]
    public async Task RefusesAStaticIndexBeyondTheTable()
    {
        // Static index 99 does not exist (the table has 99 entries, 0 to 98).
        await Assert
            .That(() => QpackDecoder.Decode(Convert.FromHexString("0000ff24")))
            .Throws<InvalidDataException>();
    }

    [Test]
    public async Task RefusesATruncatedLiteral()
    {
        await Assert
            .That(() => QpackDecoder.Decode(Convert.FromHexString("0000510b2f696e")))
            .Throws<InvalidDataException>();
    }

    [Test]
    [Arguments("f1e3c2e5f23a6ba0ab90f4fe")]
    [Arguments("ffffffff")]
    public async Task RefusesBadHuffmanPaddingAndTheEosSymbol(string hex)
    {
        await Assert
            .That(() => Huffman.Decode(Convert.FromHexString(hex)))
            .Throws<InvalidDataException>();
    }

    [Test]
    public async Task EncodesAResponseThatTheDecoderReadsBack()
    {
        var section = QpackEncoder.EncodeResponse(
            200,
            [
                new HeaderField("sec-webtransport-http3-draft", "draft02"),
                new HeaderField("wt-protocol", "\"proto-a\""),
            ]
        );

        var fields = QpackDecoder.Decode(section);

        await Assert
            .That(fields.Select(f => (f.Name, f.Value)).ToArray())
            .IsEquivalentTo(
                new[]
                {
                    (":status", "200"),
                    ("sec-webtransport-http3-draft", "draft02"),
                    ("wt-protocol", "\"proto-a\""),
                }
            );
    }

    [Test]
    public async Task EncodesANon200StatusAsALiteral()
    {
        var fields = QpackDecoder.Decode(QpackEncoder.EncodeResponse(400, []));

        await Assert.That(fields.Single()).IsEqualTo(new HeaderField(":status", "400"));
    }
}
