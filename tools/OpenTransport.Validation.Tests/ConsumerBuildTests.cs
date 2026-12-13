// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The two packages as a consumer gets them. A project that references the OpenTransport.Validation package and
/// treats warnings as errors builds with no error and runs: the analyzers of Corvus.Text.Json, which the package
/// depends on, do not reach it (issue #47 of this repository, buildTransitive/OpenTransport.Validation.targets). Both packages carry
/// the third-party notices and the licence texts of what they hold or depend on. The libraries are packed from
/// this build, and the consumer lives outside the repository, restores offline from that pack and the local
/// package cache, and targets the framework of this test.
/// </summary>
/// <remarks>
/// Every test here runs <c>dotnet pack</c> over a project of the repository, and two packs of one project write the
/// same files under its <c>obj</c> directory (a pack that fails with "being used by another process" on the
/// nuspec). The tests of this class therefore do not run in parallel with each other.
/// </remarks>
[NotInParallel("pack")]
internal sealed class ConsumerBuildTests
{
    private const string VERSION = "0.0.0-consumer-check";

    // A System.Text.Json lookup with a string literal and a call of the library's string overload: both have a
    // ReadOnlySpan<byte> overload, which is what CTJ001 fires on.
    private const string CONSUMER_PROGRAM = """
        using System.Text.Json;
        using OpenTransport.Validation;

        namespace Consumer;

        internal static class Program
        {
            private static int Main()
            {
                using var document = JsonDocument.Parse("{\"format\":\"1.0\"}");
                var format = document.RootElement.GetProperty("format").GetString();
                var found = document.RootElement.TryGetProperty("format", out _);
                var result = new SpecValidator().Validate("{}");
                System.Console.WriteLine($"{format} {found} {result.IsValid}");
                return 0;
            }
        }
        """;

    [Test]
    public async Task AConsumerThatTreatsWarningsAsErrorsBuildsWithNoErrorAndRuns()
    {
        var work = Directory.CreateTempSubdirectory("ot-consumer-check-");
        try
        {
            var feed = Path.Combine(work.FullName, "feed");
            var pack = await PackAsync("OpenTransport.Validation", feed).ConfigureAwait(false);
            await Assert.That(pack.ExitCode).IsEqualTo(0).Because(pack.Output);
            var cache = await GlobalPackagesFolderAsync().ConfigureAwait(false);

            await File.WriteAllTextAsync(
                    Path.Combine(work.FullName, "nuget.config"),
                    $"""
                    <?xml version="1.0" encoding="utf-8"?>
                    <configuration>
                      <packageSources>
                        <clear />
                        <add key="pack" value="{feed}" />
                        <add key="cache" value="{cache}" />
                      </packageSources>
                    </configuration>
                    """
                )
                .ConfigureAwait(false);
            await File.WriteAllTextAsync(
                    Path.Combine(work.FullName, "Consumer.csproj"),
                    $"""
                    <Project Sdk="Microsoft.NET.Sdk">
                      <PropertyGroup>
                        <OutputType>Exe</OutputType>
                        <TargetFramework>{TargetFramework()}</TargetFramework>
                        <Nullable>enable</Nullable>
                        <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                        <AnalysisLevel>latest-all</AnalysisLevel>
                        <RestorePackagesPath>packages</RestorePackagesPath>
                      </PropertyGroup>
                      <ItemGroup>
                        <PackageReference Include="OpenTransport.Validation" Version="{VERSION}" />
                      </ItemGroup>
                    </Project>
                    """
                )
                .ConfigureAwait(false);
            await File.WriteAllTextAsync(
                    Path.Combine(work.FullName, "Program.cs"),
                    CONSUMER_PROGRAM
                )
                .ConfigureAwait(false);

            var build = await RunAsync(work.FullName, "build", "Consumer.csproj", "-nologo")
                .ConfigureAwait(false);
            await Assert.That(build.ExitCode).IsEqualTo(0).Because(build.Output);
            await Assert.That(build.Output).DoesNotContain("CTJ0");

            var run = await RunAsync(
                    work.FullName,
                    "run",
                    "--no-build",
                    "--project",
                    "Consumer.csproj"
                )
                .ConfigureAwait(false);
            await Assert.That(run.ExitCode).IsEqualTo(0).Because(run.Output);
            await Assert.That(run.Output.Trim()).IsEqualTo("1.0 True False");
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    [Test]
    [Arguments("OpenTransport.Validation")]
    [Arguments("OpenTransport.Validation.Testing")]
    public async Task APackageCarriesTheNoticesAndTheLicenceTexts(string project)
    {
        var work = Directory.CreateTempSubdirectory("ot-notices-check-");
        try
        {
            var pack = await PackAsync(project, work.FullName).ConfigureAwait(false);
            await Assert.That(pack.ExitCode).IsEqualTo(0).Because(pack.Output);
            using var package = await ZipFile
                .OpenReadAsync(Directory.GetFiles(work.FullName, project + ".*.nupkg").Single())
                .ConfigureAwait(false);
            var entries = package.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
            string[] required =
            [
                "LICENSE.md",
                "SPEC-LICENSE.md",
                "THIRD-PARTY-NOTICES.md",
                "licenses/Apache-2.0.txt",
                "licenses/MIT-dotnet-runtime.txt",
                "licenses/MIT-msbuild.txt",
                "licenses/MIT-regress.txt",
            ];
            var missing = required.Where(name => !entries.Contains(name));
            await Assert.That(string.Join(", ", missing)).IsEqualTo(string.Empty);

            var nuspecEntry = package.Entries.Single(e => e.FullName == project + ".nuspec");
            using var reader = new StreamReader(
                await nuspecEntry.OpenAsync().ConfigureAwait(false)
            );
            var nuspec = await reader.ReadToEndAsync().ConfigureAwait(false);
            await Assert.That(nuspec).Contains("<license type=\"file\">LICENSE.md</license>");
            await Assert
                .That(nuspec)
                .Contains("<requireLicenseAcceptance>true</requireLicenseAcceptance>");
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    // The library packed from this build, so that the consumer gets exactly what was built.
    private static Task<(int ExitCode, string Output)> PackAsync(string project, string output) =>
        RunAsync(
            Path.GetTempPath(),
            "pack",
            Path.Combine(Root(), "src", project),
            "--no-build",
            "-c",
            typeof(ConsumerBuildTests)
                .Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!
                .Configuration,
            "-o",
            output,
            $"-p:Version={VERSION}",
            "-nologo"
        );

    // The framework of this test, as a target framework moniker (net11.0 for .NETCoreApp,Version=v11.0).
    private static string TargetFramework()
    {
        var name = new FrameworkName(
            typeof(ConsumerBuildTests)
                .Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!
                .FrameworkName
        );
        return string.Create(
            CultureInfo.InvariantCulture,
            $"net{name.Version.Major}.{name.Version.Minor}"
        );
    }

    // The machine's NuGet package cache: the repository's restore has put every package the consumer needs there.
    private static async Task<string> GlobalPackagesFolderAsync()
    {
        var locals = await RunAsync(
                Path.GetTempPath(),
                "nuget",
                "locals",
                "global-packages",
                "--list"
            )
            .ConfigureAwait(false);
        const string PREFIX = "global-packages: ";
        return locals
            .Output.Split('\n')
            .Select(line => line.Trim())
            .Single(line => line.StartsWith(PREFIX, StringComparison.Ordinal))[PREFIX.Length..];
    }

    private static string Root()
    {
        for (
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            dir is not null;
            dir = dir.Parent
        )
        {
            if (File.Exists(Path.Combine(dir.FullName, "spec", "catalog.md")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("the repository root was not found");
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(
        string directory,
        params IReadOnlyList<string> arguments
    )
    {
        var start = new ProcessStartInfo(
            Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet"
        )
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var standard = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().ConfigureAwait(false);
        var output = new StringBuilder();
        output.Append(await standard.ConfigureAwait(false));
        output.Append(await error.ConfigureAwait(false));
        return (process.ExitCode, output.ToString());
    }
}
