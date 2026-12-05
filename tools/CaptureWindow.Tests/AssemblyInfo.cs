using System.Runtime.Versioning;

// The tools under test run where System.Net.Quic does; their assemblies say so, and so does this one.
[assembly: SupportedOSPlatform("linux")]
[assembly: SupportedOSPlatform("macos")]
[assembly: SupportedOSPlatform("windows")]
