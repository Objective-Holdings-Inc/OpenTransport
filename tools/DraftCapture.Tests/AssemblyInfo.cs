using System.Runtime.Versioning;

// The tool under test runs where System.Net.Quic does; its assembly says so, and so does this one.
[assembly: SupportedOSPlatform("linux")]
[assembly: SupportedOSPlatform("macos")]
[assembly: SupportedOSPlatform("windows")]
