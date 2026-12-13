#!/usr/bin/env dotnet
// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
// The repository gate. Two checks over the tracked files:
//   1. Banned packages (no secret needed): no tracked project, props, targets, lock file or file-based
//      app may reference a package whose id equals or starts with a banned id (no commercial or
//      community-licensed test dependencies in any Objective-Holdings repo). Runs first, always.
//      A project file is parsed as XML: a reference split over several lines, a ">" inside an attribute
//      value, an Include list ("a;b"), either quote style, a character reference and any letter case of
//      the element and attribute names are all found, and a reference inside an XML comment is none. A
//      project file that is not well-formed XML is an error (exit 2), never a clean file. An id that an
//      MSBuild property or item list builds ("Fluent$(X)", "@(List)") is not evaluated and is not found.
//   2. Banned terms: a tracked file mentions a term that must never ship in this repo (product, tenant
//      or personal names of the organisation that sponsors it). The terms are not stored here: they
//      come from the OT_BANNED_TERMS environment variable (a regular expression), set from the
//      repository variable BANNED_TERMS in CI and from the maintainer's own environment locally.
//   dotnet Scripts/BannedTerms.cs              both checks: exit 0 clean, 1 hit, 2 usage or error
//                                              (OT_BANNED_TERMS unset, git ls-files failed, or a
//                                              project file is not well-formed XML)
//   dotnet Scripts/BannedTerms.cs packages     the package check only, needs no variable
//   dotnet Scripts/BannedTerms.cs self-test    the package matcher against built-in samples
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

// Package ids that no project of this repository may reference, matched by equality or prefix and
// ignoring case. Extend this array to ban another. The json-everything packages carry the Open Source
// Maintenance Fee agreement, not a permissive licence (OpenTransport-archive#87).
string[] bannedPackages =
[
    "FluentAssertions",
    "JsonSchema.Net",
    "JsonPointer.Net",
    "Json.More.Net",
];

// The project-file elements that name a package, and the attributes that carry its id (a `;` list).
// The names are compared without regard to case.
string[] packageItems =
[
    "PackageReference",
    "PackageVersion",
    "GlobalPackageReference",
    "PackageDownload",
];
string[] idAttributes = ["Include", "Update"];

if (args.Length > 0 && args[0] == "self-test")
{
    return SelfTest();
}

if (args.Length > 0 && args[0] != "packages")
{
    Console.Error.WriteLine("usage: BannedTerms.cs [packages | self-test]");
    return 2;
}

string[] names;
try
{
    names = TrackedFiles();
}
catch (InvalidOperationException e)
{
    Console.Error.WriteLine("banned-terms: cannot list the tracked files: " + e.Message);
    return 2;
}

var packageHits = 0;
var unreadable = 0;
foreach (var name in names)
{
    if (!File.Exists(name) || !IsPackageFile(name))
    {
        continue;
    }

    List<int> lines;
    try
    {
        lines = [.. BannedPackageLines(name, File.ReadAllText(name))];
    }
    catch (XmlException e)
    {
        Console.WriteLine($"{name}: could not be read as XML: {e.Message}");
        unreadable++;
        continue;
    }

    foreach (var line in lines)
    {
        Console.WriteLine($"{name}:{line}: banned package");
        packageHits++;
    }
}

if (unreadable > 0)
{
    Console.WriteLine($"banned-packages: {unreadable} project file(s) not read");
    return 2;
}

Console.WriteLine(
    packageHits == 0 ? "banned-packages: ok" : $"banned-packages: {packageHits} hit(s)"
);
if (args.Length > 0)
{
    return packageHits == 0 ? 0 : 1;
}

var pattern = Environment.GetEnvironmentVariable("OT_BANNED_TERMS");
if (string.IsNullOrWhiteSpace(pattern))
{
    Console.Error.WriteLine(
        "OT_BANNED_TERMS is not set; set it to a regular expression (see CONTRIBUTING.md)."
    );
    return packageHits == 0 ? 2 : 1;
}

var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
var hits = 0;
foreach (var name in names)
{
    if (!File.Exists(name))
    {
        continue;
    }

    if (Array.IndexOf(File.ReadAllBytes(name), (byte)0) >= 0)
    {
        continue;
    }

    var lineNumber = 0;
    foreach (var line in File.ReadLines(name))
    {
        lineNumber++;
        if (regex.IsMatch(line))
        {
            Console.WriteLine($"{name}:{lineNumber}: banned term");
            hits++;
        }
    }
}

Console.WriteLine(hits == 0 ? "banned-terms: ok" : $"banned-terms: {hits} hit(s)");
return hits == 0 && packageHits == 0 ? 0 : 1;

string[] TrackedFiles()
{
    using var list = Process.Start(
        new ProcessStartInfo("git", "ls-files -z") { RedirectStandardOutput = true }
    )!;
    var output = list.StandardOutput.ReadToEnd();
    list.WaitForExit();
    if (list.ExitCode != 0)
    {
        throw new InvalidOperationException($"git ls-files exited with {list.ExitCode}");
    }

    return output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
}

static bool IsPackageFile(string name) =>
    name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith(".proj", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith(".props", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith(".targets", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
    || Path.GetFileName(name) == "packages.lock.json";

// The 1-based line of every banned package id in the whole text of one file. A project file is read as
// XML, so an element may spread its attributes over several lines, an attribute may hold a `;`-separated
// list, and either quote style is legal. The file is read as a whole, never line by line.
// MSBuild item types and metadata are case-insensitive, and so are the element and attribute names here.
// Throws XmlException for a project file that is not well-formed or that holds a DTD (a DTD is refused, never resolved).
IEnumerable<int> BannedPackageLines(string name, string text)
{
    bool Banned(string id) =>
        bannedPackages.Any(b => id.Trim().StartsWith(b, StringComparison.OrdinalIgnoreCase));

    int LineOf(int index) => text.AsSpan(0, index).Count('\n') + 1;

    if (Path.GetFileName(name) == "packages.lock.json")
    {
        foreach (
            Match key in Regex.Matches(
                text,
                "\"([^\"]+)\"\\s*:",
                RegexOptions.None,
                TimeSpan.FromSeconds(5)
            )
        )
        {
            if (Banned(key.Groups[1].Value))
            {
                yield return LineOf(key.Index);
            }
        }
    }
    else if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
    {
        foreach (
            Match directive in Regex.Matches(
                text,
                @"^[ \t]*#:package[ \t]+([^\s@]+)",
                RegexOptions.Multiline,
                TimeSpan.FromSeconds(5)
            )
        )
        {
            if (Banned(directive.Groups[1].Value))
            {
                yield return LineOf(directive.Groups[1].Index);
            }
        }
    }
    else
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        using var reader = XmlReader.Create(new StringReader(text), settings);
        var document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        foreach (
            var element in document
                .Descendants()
                .Where(e => IsNamed(e.Name.LocalName, packageItems))
        )
        {
            foreach (
                var attribute in element
                    .Attributes()
                    .Where(a => IsNamed(a.Name.LocalName, idAttributes))
            )
            {
                if (attribute.Value.Split(';').Any(Banned))
                {
                    yield return ((IXmlLineInfo)attribute).LineNumber;
                }
            }
        }
    }
}

static bool IsNamed(string name, string[] candidates) =>
    candidates.Contains(name, StringComparer.OrdinalIgnoreCase);

// Each sample is (file name, text, expected hit count).
int SelfTest()
{
    (string Name, string Text, int Expected)[] samples =
    [
        (
            "a.csproj",
            "<Project><PackageReference Include=\"FluentAssertions\" Version=\"8\" /></Project>",
            1
        ),
        (
            "a.csproj",
            "<Project>\n<PackageReference\n  Include=\"FluentAssertions\"\n  Version=\"8\"\n/>\n</Project>",
            1
        ),
        ("a.csproj", "<PackageReference Include=\"TUnit;fluentassertions\" />", 1),
        ("a.csproj", "<PackageReference Include=\"FluentAssertions.Json\" Version=\"8\" />", 1),
        ("a.csproj", "<PackageReference Include='FluentAssertions' />", 1),
        ("a.csproj", "<PackageReference Include=\"JsonSchema.Net\" Version=\"9.7.0\" />", 1),
        ("a.csproj", "<PackageReference Include=\"JsonPointer.Net\" Version=\"7.1.0\" />", 1),
        ("a.csproj", "<PackageReference Include=\"Json.More.Net\" Version=\"3.1.0\" />", 1),
        ("a.csproj", "<PackageReference Include=\"Corvus.Text.Json\" Version=\"[5.8.14]\" />", 0),
        ("a.csproj", "<PackageReference Update=\"FluentAssertions\" Version=\"8\" />", 1),
        ("a.fsproj", "<PackageReference Include=\"FluentAssertions\" />", 1),
        ("a.vbproj", "<PackageReference Include=\"FluentAssertions\" />", 1),
        (
            "Directory.Packages.props",
            "<PackageVersion Include=\"FluentAssertions\" Version=\"8\" />",
            1
        ),
        (
            "Directory.Build.targets",
            "<GlobalPackageReference Include=\"FluentAssertions\" Version=\"8\" />",
            1
        ),
        (
            "packages.lock.json",
            "{\n \"dependencies\": {\n  \"net11.0\": {\n   \"FluentAssertions\": { \"type\": \"Direct\" }\n  }\n }\n}",
            1
        ),
        ("tool.cs", "#!/usr/bin/env dotnet\n#:package FluentAssertions@8.0.0\nreturn 0;", 1),
        ("a.csproj", "<PackageReference Include=\"TUnit\" Version=\"1.76.45\" />", 0),
        ("a.csproj", "<!-- no FluentAssertions here --><Project />", 0),
        ("tool.cs", "#:package TUnit@1.76.45\nvar text = \"#:package FluentAssertions\";", 0),
        ("packages.lock.json", "{ \"dependencies\": { \"TUnit\": { \"type\": \"Direct\" } } }", 0),
        // a ">" inside an attribute value, before the Include attribute
        (
            "a.csproj",
            "<Project>\n  <ItemGroup>\n    <PackageReference Condition=\"$(A) > 1\" Include=\"FluentAssertions\" Version=\"8\" />\n  </ItemGroup>\n</Project>",
            1
        ),
        (
            "Build.proj",
            "<Project><PackageReference Include=\"JsonSchema.Net\" Version=\"9\" /></Project>",
            1
        ),
        (
            "a.csproj",
            "<Project><PackageDownload Include=\"Json.More.Net\" Version=\"[3.0.0]\" /></Project>",
            1
        ),
        (
            "a.csproj",
            "<Project><packagereference include=\"FluentAssertions\" version=\"8\" /></Project>",
            1
        ),
        (
            "a.csproj",
            "<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"><PackageReference Include=\"FluentAssertions\" /></Project>",
            1
        ),
        ("a.csproj", "<Project><PackageReference Include=\"&#70;luentAssertions\" /></Project>", 1),
        (
            "a.csproj",
            "<Project>\n<!-- <PackageReference Include=\"FluentAssertions\" /> -->\n</Project>",
            0
        ),
    ];
    // a project file that is not well-formed XML is an error of the gate, never a clean file
    (string Name, string Text)[] unreadable =
    [
        ("a.csproj", "<Project><PackageReference Include=\"FluentAssertions\"></Project>"),
        ("a.props", "<!DOCTYPE Project [<!ENTITY e \"FluentAssertions\">]><Project />"),
    ];
    var failures = 0;
    foreach (var (name, text, expected) in samples)
    {
        var found = BannedPackageLines(name, text).Count();
        if (found != expected)
        {
            Console.WriteLine(
                $"self-test: {name} expected {expected} hit(s), found {found}: {text.ReplaceLineEndings(" ")}"
            );
            failures++;
        }
    }

    // the files the gate reads: every MSBuild project, props and targets file, a file-based app and a lock file
    foreach (
        var projectFile in new[]
        {
            "a.csproj",
            "a.fsproj",
            "a.vbproj",
            "Build.proj",
            "Directory.Packages.props",
            "Directory.Build.targets",
            "tool.cs",
            "sub/packages.lock.json",
            "Build.PROJ",
        }
    )
    {
        if (!IsPackageFile(projectFile))
        {
            Console.WriteLine($"self-test: {projectFile} is not read by the gate");
            failures++;
        }
    }

    foreach (var otherFile in new[] { "README.md", "a.json", "a.csproj.user.txt" })
    {
        if (IsPackageFile(otherFile))
        {
            Console.WriteLine($"self-test: {otherFile} is read by the gate and is no project file");
            failures++;
        }
    }

    foreach (var (name, text) in unreadable)
    {
        try
        {
            _ = BannedPackageLines(name, text).ToList();
            Console.WriteLine(
                $"self-test: {name} expected an XML error, found none: {text.ReplaceLineEndings(" ")}"
            );
            failures++;
        }
        catch (XmlException)
        {
            // the expected outcome: the gate reports the file as unreadable
        }
    }

    Console.WriteLine(
        failures == 0
            ? $"self-test: ok ({samples.Length + unreadable.Length} samples)"
            : $"self-test: {failures} failure(s)"
    );
    return failures == 0 ? 0 : 1;
}
