// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace DraftCapture.Tests;

/// <summary>
/// Bytes recorded from real clients (conformance/captures). Each value is the exact payload the client
/// sent; the file named in the comment holds the same hex next to the decoded form.
/// </summary>
internal static class CapturedVectors
{
    // chrome-all-1.json (Chrome 158.0.8127.88): SETTINGS payload.
    public const string CHROME_SETTINGS =
        "01800100000680004000074064330180ffd27701ab60374201c0000019283ba87d8983d0cb";

    // chrome-all-1.json: request field section of the extended CONNECT.
    public const string CHROME_FIELD_SECTION =
        "0000d7cf508b089d5c0b8170dc69c1003f51866083ad36d85f2f00b95d8749c87a3f89f058d360ea4567b13f2f0e4148b782c69b07522b3d895a74a6b65692c1ca900b01315f4b909d29aee30c044eae05c0b86e340700df";

    // chrome-wt-protocols-1.json: the same request with the protocols option set.
    public const string CHROME_PROTOCOLS_FIELD_SECTION =
        "0000d7cf508b089d5c0b8170dc65f71e0751866083ad36d85f2f00b95d8749c87a3f89f058d360ea4567b13f2f0e4148b782c69b07522b3d895a74a6b65692c1ca900b01315f4b909d29aee30c044eae05c0b86e32d81d7f2f09f09587dc66a071d055abb0e9390f423f91fe6bb0e93ac3fe7e94fe6bb0e93ad1ff3f";

    // firefox-all-1.json (Firefox 161.0): SETTINGS payload.
    public const string FIREFOX_SETTINGS = "01800100000714ab6037420180ffd2770133010801";

    // firefox-all-1.json: request field section.
    public const string FIREFOX_FIELD_SECTION =
        "0000cfd7508b089d5c0b8170dc65f75e7751866083ad36d85f2f00b95d8749c87a3f89f058d360ea4567b13f5f50b5d07f66a281b0dae053fafc087ed4ce6aadf2a7979c89c6bed4b3bdc0b815c1fda988a4ea76040080010054c26b0b29fcb01702b83fdd5f398b2d4b70ddf45abefb4005df5f10929bd9abfa5242cb40d25fa523b3e94f684c9f2f0e4148b782c69b07522b3d895a74a6b65692c1ca900b810f5f4b909d29aee30c044eae05c0b86e32f89b7f2f034148b4a549275a42a13f89f058d360ea4567b13f2f034148b4a549275a93c85f85a8eb10f6232f034148b4a549275906497f8640e92ac8324b2eaec31ec327d783b606bf2daec1cd48ff86a8eb10649cbfe7";

    // rust-wtransport-all-1.json (wtransport 0.7.2): SETTINGS payload, ids as the client wrote them
    // (0xc671706a is written as an 8-byte variable-length integer).
    public const string WTRANSPORT_SETTINGS = "ab6037420133010100c0000000c671706a0108010700";

    // rust-wtransport-all-1.json: request field section.
    public const string WTRANSPORT_FIELD_SECTION =
        "0000508b089d5c0b8170dc682fb60fcf51866083ad36d85f2f00b95d8749c87a3f89f058d360ea4567b13f5f07849d29ad1f";
}
