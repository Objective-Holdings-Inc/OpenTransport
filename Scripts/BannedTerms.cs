#!/usr/bin/env dotnet
// The repository gate. Three checks:
//   1. Banned packages named by the repository (no secret needed): no tracked file may name a package whose
//      id equals or starts with a banned id (no commercial or community-licensed test dependencies in any
//      Objective-Holdings repo). Runs first, always. Paths are relative to the root of the repository, wherever
//      the gate is started. Files are decoded as the tools that read them decode them (a byte order mark, UTF-16).
//      The files it reads:
//        - every tracked file whose first element is Project (any name or extension: .csproj, .props, .targets,
//          .projitems, .shproj, .csproj.user, a file an Import names, a file called .cs), and every file named
//          *proj, .props, .targets, .projitems or .shproj. A project file is parsed as XML (a DTD is refused): a
//          reference split over several lines, a ">" inside an attribute value, an Include list ("a;b"), either
//          quote style, a character reference, a namespace prefix and any letter case of the element and attribute
//          names are all found, and a reference inside an XML comment is none. The items read are
//          PackageReference, PackageVersion, GlobalPackageReference, PackageDownload and DotNetCliToolReference (Include and Update), the
//          Sdk of Project and Import and the Name of an Sdk element, and the Known*Pack and KnownFrameworkReference
//          items (every attribute and child element of one).
//        - packages.config and packages.<name>.config (the id of each package), packages.lock.json and
//          packages.<name>.lock.json (every key), .nuspec files (every dependency), global.json (msbuild-sdks),
//          dotnet-tools.json (tools), and the #:package and #:sdk directives of a file-based app (every tracked
//          .cs file; a `#:` line the gate does not understand is an error).
//        - Reference, Analyzer and ReferencePath items (the assembly name and the file name of a HintPath).
//      A file that is not well-formed (XML or JSON), or that is no text, is an error (exit 2), never a clean file.
//      An id that MSBuild would evaluate ($(X), @(List), a wildcard, an escape such as %46) is not literal and
//      is not read as written: it is an error (exit 2), because the gate cannot tell which package it names. So is
//      everything else that decides what a restore fetches or runs and that the gate cannot read as an id: a
//      property that moves the restore output or its sources (in an MSBuild file, a response file or a #:property
//      directive), a target that is not in allowedTargets or that hooks anything but Build, CoreCompile or
//      ResolveLockFileAnalyzers, InitialTargets, TreatAsLocalProperty, an SDK that is not in allowedSdks, the tasks
//      DownloadFile, Unzip, Exec and WriteLinesToFile, a property that ends in ToolExe or ToolPath (it runs another program in place of a
//      tool of the build), a submodule, a nuget.config that moves the folders packages are kept in, an MSBuild or CallTarget task that runs a target but Build and Publish or sets a
//      restore property, a #:package of a file-based app (restored outside the repository, where `restored` does not
//      read it; a banned id is still a hit), an inline task, a task output that adds package items, a nuget.config with a
//      source other than nuget.org, a tracked response file, binary (.dll, .exe, .nupkg, .snupkg) or symbolic link
//      that points outside the repository: the gate reads the restore output at a fixed place.
//      What the gate defends against: accidents and ordinary bad faith. A contributor who edits the gate or the
//      workflow that runs it can always evade it; those files are reviewed.
//   2. Banned packages in the restored graph (`restored`), run right after `dotnet restore` and before anything
//      is built: every obj/project.assets.json under the repository (hidden directories included) is read, and
//      every library of the full graph, direct or transitive, and every package it only downloads goes through the
//      same rule, and so does the name of each file inside a library. Exit 2 when no assets file exists, when a tracked
//      C#, F# or Visual Basic project has none (it was not restored), and when an assets file is tracked.
//   3. Banned terms: a tracked file mentions a term that must never ship in this repo (product, tenant
//      or personal names of the organisation that sponsors it). The terms are not stored here: they
//      come from the OT_BANNED_TERMS environment variable (a regular expression), set from the
//      repository variable BANNED_TERMS in CI and from the maintainer's own environment locally.
//   dotnet Scripts/BannedTerms.cs              checks 1 and 3. Every check runs to the end and reports
//                                              everything it found. Exit 0 clean, 2 when any check could not
//                                              run or a file could not be read (OT_BANNED_TERMS unset or not a
//                                              regular expression, git failed, a file that is not well-formed, an
//                                              id that is not literal), else 1 when anything was found
//   dotnet Scripts/BannedTerms.cs packages     check 1 only, needs no variable
//   dotnet Scripts/BannedTerms.cs restored     check 2 only, needs a restore and no variable
//   dotnet Scripts/BannedTerms.cs self-test    the matchers against built-in samples, then this script
//                                              itself over temporary repositories (the exit codes, the reported
//                                              line, a run from a subdirectory)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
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
    "DotNetCliToolReference",
];
string[] idAttributes = ["Include", "Update"];

// global.json and the tool manifest are read by tools that allow comments and a trailing comma; so does the gate.
var readerOptions = new JsonReaderOptions
{
    CommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
};

// File names (without regard to case) whose extension marks an MSBuild file, imported or built.
string[] projectExtensions = [".props", ".targets", ".projitems", ".shproj"];

// Properties that move the restore output or its sources: a tracked MSBuild file may not set them, because the gate reads the restore output of each project at obj/project.assets.json (exit 2).
string[] restorePlacement =
[
    "BaseIntermediateOutputPath",
    "MSBuildProjectExtensionsPath",
    "RestoreOutputPath",
    "ProjectAssetsFile",
    "RestoreSources",
    "RestoreAdditionalProjectSources",
    "RestoreFallbackFolders",
    "RestorePackagesPath",
    "RestoreConfigFile",
    "RestoreAdditionalProjectFallbackFolders",
    "RestoreRootConfigDirectory",
    "RestoreRepositoryPath",
    "RestoreTaskAssemblyFile",
    "UseArtifactsOutput",
    "ArtifactsPath",
    "DotnetCliToolTargetFramework",
    "RestoreDotnetCliToolReferences",
];

// The targets a tracked MSBuild file may hook with BeforeTargets or AfterTargets: the restore runs a graph of targets
// (Restore, Collect*, and whatever a target names in BeforeTargets or InitialTargets), and a target that runs inside it
// can rewrite what it restores. Add a name here only when a project of this repository needs it.
string[] allowedHooks = ["Build", "CoreCompile", "ResolveLockFileAnalyzers"];

// The targets a tracked MSBuild file may define by name: a target that has the name of one of the SDK is run in its place, by
// the restore too, with no hook to read. Add a name here only when a project of this repository needs it.
string[] allowedTargets =
[
    "PackTaskAssemblies",
    "PublishValidatorWeb",
    "OpenTransportValidateSpec",
    "OpenTransportValidationRemoveCorvusAnalyzers",
];

// The MSBuild SDKs a tracked file may name (an SDK is a package that runs targets in the restore).
string[] allowedSdks =
[
    "Microsoft.NET.Sdk",
    "Microsoft.NET.Sdk.Web",
    "Microsoft.NET.Sdk.BlazorWebAssembly",
];

// The targets the MSBuild and CallTarget tasks may run: a nested build is not the restore.
string[] allowedNestedTargets = ["Build", "Publish"];

// Tasks that fetch, unpack or run what the gate cannot read.
string[] refusedTasks = ["DownloadFile", "Unzip", "Exec", "WriteLinesToFile"];

// Tracked binaries that may hold a banned package under another name.
string[] binaryExtensions = [".dll", ".exe", ".nupkg", ".snupkg"];

// The directives of a file-based app that the gate understands; any other `#:` line is exit 2.
string[] directiveNames = ["package", "sdk", "property", "project"];

if (args.Length > 0 && args[0] == "self-test")
{
    return SelfTest();
}

if (args.Length > 0 && args[0] is not ("packages" or "restored"))
{
    Console.Error.WriteLine("usage: BannedTerms.cs [packages | restored | self-test]");
    return 2;
}

// Every check runs to the end. An error (a file that cannot be read, a check that cannot run) makes the exit
// code 2 whatever else was found, a finding makes it 1, nothing makes it 0.
var errors = 0;
var hits = 0;

// Every path below is relative to the root of the repository, wherever the gate is started.
string[] names;
try
{
    Directory.SetCurrentDirectory(RepositoryRoot());
    names = TrackedFiles();
    // a submodule is a path of the repository that holds files this repository does not track: the gate cannot read them
    foreach (var gitlink in Gitlinks())
    {
        Console.WriteLine($"{gitlink}: a submodule brings in files the gate cannot read");
        errors++;
    }
}
catch (Exception e)
    when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
{
    Console.Error.WriteLine("banned-terms: cannot list the tracked files: " + e.Message);
    return 2;
}

if (args is ["restored"])
{
    // an assets file that is tracked was not written by this restore: the one that was is not the one that is read
    foreach (
        var tracked in names.Where(n =>
            Path.GetFileName(n).Equals("project.assets.json", StringComparison.OrdinalIgnoreCase)
        )
    )
    {
        Console.WriteLine($"{tracked}: a tracked assets file is not the output of this restore");
        errors++;
    }

    // hidden and system directories are entered, and an unreadable one is an error: a project may put its obj anywhere
    List<string> assets;
    try
    {
        assets =
        [
            .. Directory
                .EnumerateFiles(
                    ".",
                    "project.assets.json",
                    new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        AttributesToSkip = 0,
                        IgnoreInaccessible = false,
                    }
                )
                .Order(StringComparer.Ordinal),
        ];
    }
    catch (Exception e) when (e is UnauthorizedAccessException or IOException)
    {
        Console.WriteLine($"banned-packages (restored): cannot list the assets files: {e.Message}");
        return 2;
    }

    if (assets.Count == 0)
    {
        Console.Error.WriteLine(
            "banned-packages (restored): no project.assets.json under the repository; restore first, nothing was checked"
        );
        return 2;
    }

    // a tracked project without the assets file of its restore (at the place packages mode makes it keep) was not checked
    foreach (
        var project in names.Where(n =>
            n.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase)
        )
    )
    {
        var expected = Path.Combine(
            Path.GetDirectoryName(project) ?? string.Empty,
            "obj",
            "project.assets.json"
        );
        if (!File.Exists(expected))
        {
            Console.WriteLine(
                $"{project}: no {expected}: it was not restored, so its graph was not checked"
            );
            errors++;
        }
    }

    foreach (var file in assets)
    {
        try
        {
            foreach (var problem in RestoredProblems(File.ReadAllText(file)))
            {
                Console.WriteLine(
                    $"{file}:{problem.Line}: banned package {problem.Id} in the restored graph"
                );
                hits++;
            }
        }
        catch (Exception e)
            when (e
                    is JsonException
                        or InvalidDataException
                        or InvalidOperationException
                        or IOException
                        or UnauthorizedAccessException
            )
        {
            Console.WriteLine($"{file}: could not be read as a restore assets file: {e.Message}");
            errors++;
        }
    }

    Console.WriteLine(
        errors > 0
            ? $"banned-packages (restored): {errors} error(s) (a file not read, not restored or refused), {hits} hit(s)"
        : hits == 0 ? $"banned-packages (restored): ok ({assets.Count} assets file(s))"
        : $"banned-packages (restored): {hits} hit(s)"
    );
    return errors > 0 ? 2
        : hits == 0 ? 0
        : 1;
}

foreach (var name in names)
{
    // a tracked symbolic link is read as the file it points to: one that points inside the repository is that file, read
    // under its own name; one that points outside is a file the review never saw
    if (new FileInfo(name).LinkTarget is { } target)
    {
        if (!PointsInside(name, target))
        {
            Console.WriteLine($"{name}: is a symbolic link to '{target}', outside the repository");
            errors++;
        }

        continue;
    }

    if (!File.Exists(name))
    {
        continue;
    }

    if (binaryExtensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
    {
        Console.WriteLine($"{name}: a tracked binary may carry a package the gate cannot read");
        errors++;
        continue;
    }

    List<Problem> problems;
    try
    {
        var text = DecodeText(File.ReadAllBytes(name));
        if (KindOf(name, text) is not { } kind)
        {
            continue;
        }

        problems =
        [
            .. PackageProblems(
                kind,
                text
                    ?? throw new InvalidDataException(
                        "it holds NUL bytes and is no text in any encoding the gate reads"
                    )
            ),
        ];
    }
    catch (Exception e)
        when (e
                is XmlException
                    or JsonException
                    or InvalidDataException
                    or InvalidOperationException
                    or IOException
                    or UnauthorizedAccessException
        )
    {
        Console.WriteLine($"{name}: could not be read: {e.Message}");
        errors++;
        continue;
    }

    foreach (var problem in problems)
    {
        switch (problem.Kind)
        {
            case ProblemKind.Banned:
                Console.WriteLine($"{name}:{problem.Line}: banned package");
                hits++;
                break;
            case ProblemKind.NotLiteral:
                Console.WriteLine(
                    $"{name}:{problem.Line}: package id '{problem.Id}' is not a literal id; the gate does not evaluate MSBuild"
                );
                errors++;
                break;
            default:
                Console.WriteLine($"{name}:{problem.Line}: {problem.Id}");
                errors++;
                break;
        }
    }
}

Console.WriteLine(
    errors > 0
        ? $"banned-packages: {errors} error(s) (a file not read, an id that is not literal or something refused), {hits} hit(s)"
    : hits == 0 ? "banned-packages: ok"
    : $"banned-packages: {hits} hit(s)"
);
if (args.Length > 0)
{
    return errors > 0 ? 2
        : hits == 0 ? 0
        : 1;
}

var pattern = Environment.GetEnvironmentVariable("OT_BANNED_TERMS");
if (string.IsNullOrWhiteSpace(pattern))
{
    Console.Error.WriteLine(
        "OT_BANNED_TERMS is not set; set it to a regular expression (see CONTRIBUTING.md)."
    );
    return 2;
}

Regex regex;
try
{
    regex = new Regex(
        pattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(5)
    );
}
catch (ArgumentException e)
{
    Console.Error.WriteLine("OT_BANNED_TERMS is not a regular expression: " + e.Message);
    return 2;
}

// a match that does not finish in 5 seconds is an error of that line (exit 2), never a clean line
var termHits = 0;
foreach (var name in names)
{
    if (new FileInfo(name).LinkTarget is not null || !File.Exists(name))
    {
        continue;
    }

    try
    {
        // a file that is no text in the encodings the gate reads is scanned as bytes in the other readings (Latin-1 and both
        // UTF-16 orders), so a term in a binary or in a text of an encoding the gate does not know is not passed over
        var bytes = File.ReadAllBytes(name);
        string[] views = DecodeText(bytes) is { } text
            ? [text]
            :
            [
                Encoding.Latin1.GetString(bytes),
                Encoding.Unicode.GetString(bytes),
                Encoding.BigEndianUnicode.GetString(bytes),
            ];
        var reported = new HashSet<int>();
        foreach (var view in views)
        {
            var lineNumber = 0;
            using var lines = new StringReader(view);
            while (lines.ReadLine() is { } line)
            {
                lineNumber++;
                try
                {
                    if (regex.IsMatch(line) && reported.Add(lineNumber))
                    {
                        Console.WriteLine($"{name}:{lineNumber}: banned term");
                        termHits++;
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    // a line the pattern cannot judge in time is an error, never a clean line; the run goes on
                    Console.WriteLine(
                        $"{name}:{lineNumber}: the pattern did not finish within 5 seconds"
                    );
                    errors++;
                }
            }
        }
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        Console.WriteLine($"{name}: could not be read: {e.Message}");
        errors++;
    }
}

Console.WriteLine(termHits == 0 ? "banned-terms: ok" : $"banned-terms: {termHits} hit(s)");
return errors > 0 ? 2
    : hits + termHits == 0 ? 0
    : 1;

// Whether the target of a link, read from the directory of the link, is a path inside the repository (the current directory).
static bool PointsInside(string link, string target)
{
    var root =
        Path.GetFullPath(Directory.GetCurrentDirectory()).TrimEnd(Path.DirectorySeparatorChar)
        + Path.DirectorySeparatorChar;
    var resolved = Path.GetFullPath(
        target,
        Path.GetDirectoryName(Path.GetFullPath(link)) ?? string.Empty
    );
    return resolved.StartsWith(root, StringComparison.Ordinal);
}

string RepositoryRoot()
{
    var result = Git(["rev-parse", "--show-toplevel"]);
    return result.Trim();
}

// The tracked paths that are the commit of another repository (git mode 160000): `git ls-files -s -z` gives `mode hash stage<TAB>path`.
string[] Gitlinks() =>
    [
        .. Git(["ls-files", "-s", "-z"])
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(entry => entry.StartsWith("160000 ", StringComparison.Ordinal))
            .Select(entry => entry[(entry.IndexOf('\t', StringComparison.Ordinal) + 1)..]),
    ];

string[] TrackedFiles() =>
    Git(["ls-files", "-z"]).Split('\0', StringSplitOptions.RemoveEmptyEntries);

static string Git(string[] arguments)
{
    var start = new ProcessStartInfo("git") { RedirectStandardOutput = true };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process =
        Process.Start(start) ?? throw new InvalidOperationException("git could not be started");
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"git {arguments[0]} exited with {process.ExitCode}");
    }

    return output;
}

// The text of a file, decoded as the tools that read it do (a byte order mark decides, and so does a UTF-16 file that
// starts with `<`), or null for a file that is no text (it holds NUL bytes after decoding).
static string? DecodeText(byte[] bytes)
{
    var encoding =
        bytes.Length >= 4 && bytes[0] == 0x3C && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0
            ? Encoding.UTF32
        : bytes.Length >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0x3C
            ? new UTF32Encoding(bigEndian: true, byteOrderMark: false)
        : bytes.Length >= 2 && bytes[0] == 0x3C && bytes[1] == 0 ? Encoding.Unicode
        : bytes.Length >= 2 && bytes[0] == 0 && bytes[1] == 0x3C ? Encoding.BigEndianUnicode
        : Encoding.UTF8;
    using var reader = new StreamReader(
        new MemoryStream(bytes),
        encoding,
        detectEncodingFromByteOrderMarks: true
    );
    var text = reader.ReadToEnd();
    return text.Contains('\0', StringComparison.Ordinal) ? null : text;
}

// How the gate reads a file, or null when it names no package. A file whose first element is Project is an MSBuild file
// whatever it is called (an Import can name any file, a .cs file included); the file name decides for the others.
// A file that is no text (null) is decided by its name alone.
FileKind? KindOf(string name, string? text)
{
    if (text is not null && IsProjectRoot(text))
    {
        return FileKind.Xml;
    }

    var file = Path.GetFileName(name);
    if (name.EndsWith(".rsp", StringComparison.OrdinalIgnoreCase))
    {
        return FileKind.ResponseFile;
    }

    if (file.Equals("nuget.config", StringComparison.OrdinalIgnoreCase))
    {
        return FileKind.NuGetConfig;
    }

    if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
    {
        return FileKind.FileBasedApp;
    }

    if (FileNames.LockFile().IsMatch(file))
    {
        return FileKind.LockFile;
    }

    if (file.Equals("global.json", StringComparison.OrdinalIgnoreCase))
    {
        return FileKind.GlobalJson;
    }

    if (file.Equals("dotnet-tools.json", StringComparison.OrdinalIgnoreCase))
    {
        return FileKind.ToolManifest;
    }

    var extension = Path.GetExtension(file);
    return
        FileNames.PackagesConfig().IsMatch(file)
        || extension.EndsWith("proj", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".nuspec", StringComparison.OrdinalIgnoreCase)
        || projectExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
        ? FileKind.Xml
        : null;
}

// True when the first element of the text is Project (any letter case), read as MSBuild reads a project: a DTD is
// ignored here (the file is refused later, as a DTD), and so is a namespace prefix. Text that does not start with `<`
// is no XML and is not read; text that starts with `<` and is not XML up to its first element is no project either.
static bool IsProjectRoot(string text)
{
    if (!text.AsSpan().TrimStart().StartsWith("<", StringComparison.Ordinal))
    {
        return false;
    }

    var settings = new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
    };
    try
    {
        using var reader = XmlReader.Create(new StringReader(text), settings);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                return reader.LocalName.Equals("Project", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }
    catch (XmlException)
    {
        // MSBuild cannot load such a file either
        return false;
    }
}

// What a file holds that the gate reports: the 1-based line, the id, and what kind of problem it is.
IEnumerable<Problem> PackageProblems(FileKind kind, string text) =>
    kind switch
    {
        FileKind.Xml => XmlProblems(text),
        FileKind.LockFile => JsonKeyProblems(text, null),
        FileKind.GlobalJson => JsonKeyProblems(text, "msbuild-sdks"),
        FileKind.ToolManifest => JsonKeyProblems(text, "tools"),
        FileKind.ResponseFile =>
        [
            new Problem(
                1,
                ProblemKind.Refused,
                "a response file is read by MSBuild before the project and can move the restore or add what the gate does not read; none is tracked"
            ),
        ],
        FileKind.NuGetConfig => NuGetConfigProblems(text),
        _ => DirectiveProblems(text),
    };

bool Banned(string id) =>
    bannedPackages.Any(b => id.Trim().StartsWith(b, StringComparison.OrdinalIgnoreCase));

// MSBuild reads a property ($(X)), an item list (@(List)), a wildcard, an escape (%46) and a property function
// as something other than the characters written, so the gate cannot read the id it names. Where wildcards are
// legal (a pack name pattern) only the first three count.
static bool NotLiteral(string id, bool wildcardsAllowed) =>
    id.Contains("$(", StringComparison.Ordinal)
    || id.Contains("@(", StringComparison.Ordinal)
    || id.Contains('%', StringComparison.Ordinal)
    || (!wildcardsAllowed && id.AsSpan().IndexOfAny("*?") >= 0);

// The problems of one id written at a line.
IEnumerable<Problem> IdProblems(string id, int line, Literal literal)
{
    var trimmed = id.Trim();
    if (trimmed.Length == 0)
    {
        yield break;
    }

    if (literal != Literal.NotRequired && NotLiteral(trimmed, literal == Literal.WildcardsAllowed))
    {
        yield return new Problem(line, ProblemKind.NotLiteral, trimmed);
    }

    if (Banned(trimmed))
    {
        yield return new Problem(line, ProblemKind.Banned, trimmed);
    }
}

// The problems of a project file, read as XML, so an element may spread its attributes over several lines, an
// attribute may hold a `;`-separated list, and either quote style is legal. The file is read as a whole, never line
// by line. MSBuild item types and metadata are case-insensitive, and so are the element and attribute names here.
// Throws XmlException for a file that is not well-formed or that holds a DTD (a DTD is refused, never resolved).
IEnumerable<Problem> XmlProblems(string text)
{
    var settings = new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    };
    using var reader = XmlReader.Create(new StringReader(text), settings);
    var document = XDocument.Load(reader, LoadOptions.SetLineInfo);
    var rootName = document.Root?.Name.LocalName ?? string.Empty;
    foreach (var element in document.Descendants())
    {
        var local = element.Name.LocalName;
        var line = ((IXmlLineInfo)element).LineNumber;
        if (IsNamed(local, packageItems))
        {
            foreach (var problem in AttributeIds(element, idAttributes, Literal.Required))
            {
                yield return problem;
            }
        }
        else if (IsNamed(local, ["Project", "Import"]))
        {
            foreach (var problem in AttributeIds(element, ["Sdk"], Literal.Required, sdk: true))
            {
                yield return problem;
            }

            if (
                IsNamed(local, ["Project"])
                && element
                    .Attributes()
                    .Any(a => IsNamed(a.Name.LocalName, ["TreatAsLocalProperty"]))
            )
            {
                yield return new Problem(
                    line,
                    ProblemKind.Refused,
                    "'TreatAsLocalProperty' lets a project override a property that was set on the command line, the restore properties included"
                );
            }

            if (
                IsNamed(local, ["Project"])
                && element.Attributes().Any(a => IsNamed(a.Name.LocalName, ["InitialTargets"]))
            )
            {
                yield return new Problem(
                    line,
                    ProblemKind.Refused,
                    "'InitialTargets' runs a target before every target, the restore included, and can change what it restores, which the gate cannot read"
                );
            }
        }
        else if (IsNamed(local, ["Sdk"]))
        {
            foreach (var problem in AttributeIds(element, ["Name"], Literal.Required, sdk: true))
            {
                yield return problem;
            }
        }
        else if (IsNamed(rootName, ["packages"]) && IsNamed(local, ["package"]))
        {
            foreach (var problem in AttributeIds(element, ["id"], Literal.Required))
            {
                yield return problem;
            }
        }
        else if (IsNamed(rootName, ["package"]) && IsNamed(local, ["dependency"]))
        {
            // a nuspec: a package that depends on a banned one
            foreach (var problem in AttributeIds(element, ["id"], Literal.NotRequired))
            {
                yield return problem;
            }
        }
        else if (
            local.StartsWith("Known", StringComparison.OrdinalIgnoreCase)
            && (
                local.EndsWith("Pack", StringComparison.OrdinalIgnoreCase)
                || IsNamed(local, ["KnownFrameworkReference"])
            )
        )
        {
            // the names of an item are attributes or child elements, and some are patterns on purpose
            foreach (var attribute in element.Attributes())
            {
                var literal = IsPackName(attribute.Name.LocalName)
                    ? Literal.WildcardsAllowed
                    : Literal.NotRequired;
                foreach (var part in attribute.Value.Split(';'))
                {
                    foreach (
                        var problem in IdProblems(
                            part,
                            ((IXmlLineInfo)attribute).LineNumber,
                            literal
                        )
                    )
                    {
                        yield return problem;
                    }
                }
            }

            foreach (var child in element.Elements())
            {
                var literal = IsPackName(child.Name.LocalName)
                    ? Literal.WildcardsAllowed
                    : Literal.NotRequired;
                foreach (var part in child.Value.Split(';'))
                {
                    foreach (
                        var problem in IdProblems(part, ((IXmlLineInfo)child).LineNumber, literal)
                    )
                    {
                        yield return problem;
                    }
                }
            }
        }
        else if (
            local.EndsWith("ToolExe", StringComparison.OrdinalIgnoreCase)
            || local.EndsWith("ToolPath", StringComparison.OrdinalIgnoreCase)
        )
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"'{local}' replaces a tool of the build with another program, which runs what the gate cannot read"
            );
        }
        else if (IsNamed(local, restorePlacement))
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"'{local}' moves the restore output, which the gate reads at obj/project.assets.json"
            );
        }
        else if (
            IsNamed(local, ["Target"])
            && element.Attributes().FirstOrDefault(a => IsNamed(a.Name.LocalName, ["Name"]))
                is { } targetName
            && !allowedTargets.Contains(targetName.Value, StringComparer.OrdinalIgnoreCase)
        )
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"the target '{targetName.Value}' is not one this repository defines: a target named like one of the SDK is run in its place, by the restore too"
            );
        }
        else if (IsNamed(local, ["Target"]) && HooksOutsideTheBuild(element))
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                "a target that hooks anything but Build, CoreCompile or ResolveLockFileAnalyzers may run inside the restore and change what it restores, which the gate cannot read"
            );
        }
        else if (
            IsNamed(local, ["Output"])
            && element.Attributes().FirstOrDefault(a => IsNamed(a.Name.LocalName, ["ItemName"]))
                is { } itemName
            && (IsNamed(itemName.Value, packageItems) || NotLiteral(itemName.Value, false))
        )
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"a task output that adds '{itemName.Value}' items may name packages the gate cannot read"
            );
        }
        else if (
            IsNamed(local, ["MSBuild", "CallTarget"]) && NestedBuildProblem(element) is { } nested
        )
        {
            yield return new Problem(line, ProblemKind.Refused, nested);
        }
        else if (IsNamed(local, refusedTasks))
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"the task '{local}' fetches or runs what the gate cannot read"
            );
        }
        else if (
            IsNamed(local, ["UsingTask"])
            && element.Attributes().Any(a => IsNamed(a.Name.LocalName, ["TaskFactory", "TaskBody"]))
        )
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                "an inline task runs code the gate cannot read"
            );
        }
        else if (IsNamed(local, ["Reference", "Analyzer", "ReferencePath"]))
        {
            // an assembly named like a banned package, or a file of one: the package may be vendored under any id
            foreach (var problem in AssemblyNames(element))
            {
                yield return problem;
            }
        }
    }

    // the ids of the named attributes, a `;` list; an Sdk attribute writes Name or Name/Version
    IEnumerable<Problem> AttributeIds(
        XElement element,
        string[] attributes,
        Literal literal,
        bool sdk = false
    )
    {
        foreach (
            var attribute in element.Attributes().Where(a => IsNamed(a.Name.LocalName, attributes))
        )
        {
            foreach (var part in attribute.Value.Split(';'))
            {
                var id = sdk ? part.Split('/')[0] : part;
                foreach (
                    var problem in IdProblems(id, ((IXmlLineInfo)attribute).LineNumber, literal)
                )
                {
                    yield return problem;
                }

                if (
                    sdk
                    && id.Trim().Length > 0
                    && !NotLiteral(id.Trim(), false)
                    && !Banned(id.Trim())
                    && !allowedSdks.Contains(id.Trim(), StringComparer.OrdinalIgnoreCase)
                )
                {
                    yield return new Problem(
                        ((IXmlLineInfo)attribute).LineNumber,
                        ProblemKind.Refused,
                        $"the SDK '{id.Trim()}' is not one this repository uses: an SDK is a package that runs targets in the restore"
                    );
                }
            }
        }
    }

    bool HooksOutsideTheBuild(XElement target) =>
        target
            .Attributes()
            .Where(a => IsNamed(a.Name.LocalName, ["BeforeTargets", "AfterTargets"]))
            .SelectMany(a => a.Value.Split(';'))
            .Select(hook => hook.Trim())
            .Any(hook =>
                hook.Length > 0 && !allowedHooks.Contains(hook, StringComparer.OrdinalIgnoreCase)
            );
}

// The assemblies a Reference, an Analyzer or a ReferencePath item names: the name of the assembly (Include up to the first comma)
// and the file name of the Include or of a HintPath, without the extension, as ids of banned packages.
IEnumerable<Problem> AssemblyNames(XElement item)
{
    var line = ((IXmlLineInfo)item).LineNumber;
    var include =
        item.Attributes().FirstOrDefault(a => IsNamed(a.Name.LocalName, ["Include"]))?.Value
        ?? string.Empty;
    var hints = item.Attributes()
        .Where(a => IsNamed(a.Name.LocalName, ["HintPath"]))
        .Select(a => a.Value)
        .Concat(
            item.Elements().Where(e => IsNamed(e.Name.LocalName, ["HintPath"])).Select(e => e.Value)
        );
    string[] names =
    [
        include.Split(',')[0],
        FileNameWithoutExtension(include),
        .. hints.Select(FileNameWithoutExtension),
    ];
    foreach (var name in names)
    {
        foreach (var problem in IdProblems(name, line, Literal.Required))
        {
            // one report for an item, whichever of its names is the banned one
            yield return problem;
            yield break;
        }
    }
}

// the file name of a path written with either separator, without its extension
static string FileNameWithoutExtension(string path)
{
    var name = path.Replace('\\', '/').Split('/')[^1];
    var dot = name.LastIndexOf('.', StringComparison.Ordinal);
    return dot > 0 ? name[..dot] : name;
}

// An item metadata name that holds the name of a pack (or a pattern for one): TargetingPackName, RuntimePackNamePatterns, ...
static bool IsPackName(string name) =>
    name.EndsWith("PackName", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith("PackNamePattern", StringComparison.OrdinalIgnoreCase)
    || name.EndsWith("PackNamePatterns", StringComparison.OrdinalIgnoreCase)
    || name.Equals("Include", StringComparison.OrdinalIgnoreCase);

// Why a MSBuild or CallTarget task is refused, or null: it runs targets the gate does not know (the restore is one) or sets
// a property that moves the restore.
string? NestedBuildProblem(XElement task)
{
    var targets =
        task.Attributes().FirstOrDefault(a => IsNamed(a.Name.LocalName, ["Targets"]))?.Value
        ?? string.Empty;
    foreach (
        var target in targets.Split(
            ';',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
        )
    )
    {
        if (!allowedNestedTargets.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            return $"the task '{task.Name.LocalName}' runs the target '{target}', which is not one of Build and Publish: a nested restore reads what the gate cannot";
        }
    }

    if (targets.Trim().Length == 0 && IsNamed(task.Name.LocalName, ["CallTarget"]))
    {
        return "a CallTarget with no literal target";
    }

    foreach (
        var attribute in task.Attributes()
            .Where(a =>
                IsNamed(
                    a.Name.LocalName,
                    ["Properties", "AdditionalProperties", "SetConfiguration", "GlobalProperties"]
                )
            )
    )
    {
        if (
            restorePlacement.Any(p =>
                attribute.Value.Contains(p, StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            return $"the task '{task.Name.LocalName}' sets a property that changes where the restore reads packages from";
        }
    }

    return null;
}

// A NuGet.config may name feeds that serve a package under another id than the one the gate bans: only nuget.org is a source, and
// the folders packages are kept in and read from are not moved.
IEnumerable<Problem> NuGetConfigProblems(string text)
{
    var settings = new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    };
    using var reader = XmlReader.Create(new StringReader(text), settings);
    var document = XDocument.Load(reader, LoadOptions.SetLineInfo);
    // settings that move where packages are read from or kept: the gate reads the restore output at a fixed place
    foreach (
        var moved in document
            .Descendants()
            .Where(e =>
                IsNamed(e.Name.LocalName, ["fallbackPackageFolders", "packageSourceMapping"])
                || (
                    IsNamed(e.Name.LocalName, ["add"])
                    && e.Attributes().FirstOrDefault(a => IsNamed(a.Name.LocalName, ["key"]))
                        is { } key
                    && IsNamed(key.Value, ["globalPackagesFolder", "repositoryPath"])
                )
            )
    )
    {
        yield return new Problem(
            ((IXmlLineInfo)moved).LineNumber,
            ProblemKind.Refused,
            $"'{moved.Name.LocalName}' in a NuGet.config moves where packages are read from or kept"
        );
    }

    foreach (
        var add in document
            .Descendants()
            .Where(e =>
                IsNamed(e.Name.LocalName, ["add"])
                && e.Parent is { } parent
                && IsNamed(parent.Name.LocalName, ["packageSources"])
            )
    )
    {
        var value =
            add.Attributes().FirstOrDefault(a => IsNamed(a.Name.LocalName, ["value"]))?.Value
            ?? string.Empty;
        if (
            !value.Equals("https://api.nuget.org/v3/index.json", StringComparison.OrdinalIgnoreCase)
        )
        {
            yield return new Problem(
                ((IXmlLineInfo)add).LineNumber,
                ProblemKind.Refused,
                $"a package source other than nuget.org ('{value}') may serve a banned package under another id"
            );
        }
    }
}

// A line ends as C# ends it: CR, LF, NEL (U+0085), the line separator and the paragraph separator.
static bool EndsLine(char c) =>
    c is '\r' or '\n' or (char)0x85
    || char.GetUnicodeCategory(c)
        is UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator;

// The #:package and #:sdk directives of a file-based app: `#:package Name@Version`, `#:sdk Name@Version`. A line ends
// as C# ends it (CR, LF, CRLF, U+0085, U+2028, U+2029) and may start with any white space. A `#:` line the gate does not
// understand is an error.
IEnumerable<Problem> DirectiveProblems(string text)
{
    var lineNumber = 1;
    var start = 0;
    for (var i = 0; i <= text.Length; i++)
    {
        if (i < text.Length && !EndsLine(text[i]))
        {
            continue;
        }

        // `#` and `:` may have white space between them: the compiler reads `# :` as a directive too
        var trimmed = text[start..i].TrimStart();
        if (
            trimmed.StartsWith('#', StringComparison.Ordinal)
            && trimmed[1..].TrimStart().StartsWith(':', StringComparison.Ordinal)
        )
        {
            foreach (var problem in DirectiveLine(trimmed[1..].TrimStart()[1..], lineNumber))
            {
                yield return problem;
            }
        }

        if (i < text.Length && text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
        {
            i++;
        }

        start = i + 1;
        lineNumber++;
    }
}

IEnumerable<Problem> DirectiveLine(string directive, int line)
{
    var parts = directive.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0 || !directiveNames.Contains(parts[0], StringComparer.OrdinalIgnoreCase))
    {
        yield return new Problem(
            line,
            ProblemKind.Refused,
            "a `#:` directive the gate does not understand"
        );
        yield break;
    }

    if (
        parts[0].Equals("package", StringComparison.OrdinalIgnoreCase)
        || parts[0].Equals("sdk", StringComparison.OrdinalIgnoreCase)
    )
    {
        if (parts.Length < 2)
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                "a `#:package` or `#:sdk` directive without a name"
            );
            yield break;
        }

        var id = parts[1].Split('@')[0];
        foreach (var problem in IdProblems(id, line, Literal.Required))
        {
            yield return problem;
        }

        // a package of a file-based app is restored outside the repository, and its dependencies are in no file the gate reads
        if (
            parts[0].Equals("package", StringComparison.OrdinalIgnoreCase)
            && !NotLiteral(id.Trim(), false)
            && !Banned(id.Trim())
        )
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"the package '{id.Trim()}' of a file-based app is restored outside the repository, where `restored` does not read its dependencies: none is tracked"
            );
        }

        if (
            parts[0].Equals("sdk", StringComparison.OrdinalIgnoreCase)
            && !NotLiteral(id.Trim(), false)
            && !Banned(id.Trim())
            && !allowedSdks.Contains(id.Trim(), StringComparer.OrdinalIgnoreCase)
        )
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"the SDK '{id.Trim()}' is not one this repository uses: an SDK is a package that runs targets in the restore"
            );
        }
    }
    else if (parts[0].Equals("property", StringComparison.OrdinalIgnoreCase))
    {
        var name = (parts.Length > 1 ? parts[1] : string.Empty).Split('=')[0].Trim();
        if (IsNamed(name, restorePlacement))
        {
            yield return new Problem(
                line,
                ProblemKind.Refused,
                $"the property '{name}' changes where the restore reads packages from"
            );
        }
    }
}

// The keys of a JSON file as ids, decoded from their JSON escapes: every key (member null), or the keys of the
// object that is the value of one member of the root object (any letter case). Throws JsonException for text that is
// not JSON and InvalidOperationException for a key with a surrogate escape that has no partner.
IEnumerable<Problem> JsonKeyProblems(string text, string? member)
{
    var bytes = Encoding.UTF8.GetBytes(text);
    var reader = new Utf8JsonReader(bytes, readerOptions);
    var depth = 0;
    var inMember = false;
    var found = new List<Problem>();
    while (reader.Read())
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                depth++;
                break;
            case JsonTokenType.EndObject or JsonTokenType.EndArray:
                depth--;
                if (inMember && depth == 1)
                {
                    inMember = false;
                }

                break;
            case JsonTokenType.PropertyName when member is null:
                found.AddRange(
                    IdProblems(
                        reader.GetString() ?? string.Empty,
                        LineAtByte(bytes, reader.TokenStartIndex),
                        Literal.Required
                    )
                );
                break;
            case JsonTokenType.PropertyName
                when depth == 1
                    && string.Equals(
                        member,
                        reader.GetString(),
                        StringComparison.OrdinalIgnoreCase
                    ):
                inMember = true;
                break;
            case JsonTokenType.PropertyName when inMember && depth == 2:
                found.AddRange(
                    IdProblems(
                        reader.GetString() ?? string.Empty,
                        LineAtByte(bytes, reader.TokenStartIndex),
                        Literal.Required
                    )
                );
                break;
            default:
                break;
        }
    }

    return found;
}

// The libraries of a restore assets file, every key `Id/Version`, direct and transitive alike, and the packages it only
// downloads (project.frameworks.*.downloadDependencies[].name). Throws JsonException for text that is not JSON and
// InvalidDataException for JSON that is no assets file.
IEnumerable<Problem> RestoredProblems(string text)
{
    var bytes = Encoding.UTF8.GetBytes(text);
    var reader = new Utf8JsonReader(bytes, readerOptions);
    var depth = 0;
    var inLibraries = false;
    var inDownloads = false;
    var inFiles = false;
    var nameNext = false;
    var sawLibraries = false;
    var found = new List<Problem>();
    while (reader.Read())
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                depth++;
                break;
            case JsonTokenType.EndObject or JsonTokenType.EndArray:
                depth--;
                if (inLibraries && depth == 1)
                {
                    inLibraries = false;
                }

                if (inFiles && depth == 3)
                {
                    inFiles = false;
                }

                if (inDownloads && depth == 4)
                {
                    inDownloads = false;
                }

                break;
            case JsonTokenType.PropertyName when depth == 1 && reader.ValueTextEquals("libraries"):
                inLibraries = true;
                sawLibraries = true;
                break;
            case JsonTokenType.PropertyName when inLibraries && depth == 2:
                var id = (reader.GetString() ?? string.Empty).Split('/')[0];
                if (Banned(id))
                {
                    found.Add(
                        new Problem(
                            LineAtByte(bytes, reader.TokenStartIndex),
                            ProblemKind.Banned,
                            id
                        )
                    );
                }

                break;
            case JsonTokenType.PropertyName
                when inLibraries && depth == 3 && reader.ValueTextEquals("files"):
                inFiles = true;
                break;
            case JsonTokenType.String when inFiles && depth == 4:
                // the files of a package: an assembly or a package inside it named like a banned package
                var packed = FileNameWithoutExtension(reader.GetString() ?? string.Empty);
                if (Banned(packed))
                {
                    found.Add(
                        new Problem(
                            LineAtByte(bytes, reader.TokenStartIndex),
                            ProblemKind.Banned,
                            packed
                        )
                    );
                }

                break;
            case JsonTokenType.PropertyName
                when depth == 4 && reader.ValueTextEquals("downloadDependencies"):
                inDownloads = true;
                break;
            case JsonTokenType.PropertyName
                when inDownloads && depth == 6 && reader.ValueTextEquals("name"):
                nameNext = true;
                break;
            case JsonTokenType.String when nameNext:
                nameNext = false;
                var downloaded = reader.GetString() ?? string.Empty;
                if (Banned(downloaded))
                {
                    found.Add(
                        new Problem(
                            LineAtByte(bytes, reader.TokenStartIndex),
                            ProblemKind.Banned,
                            downloaded
                        )
                    );
                }

                break;
            default:
                break;
        }
    }

    return sawLibraries
        ? found
        : throw new InvalidDataException(
            "no \"libraries\" member: this is not a restore assets file"
        );
}

static int LineAtByte(byte[] bytes, long offset) =>
    bytes.AsSpan(0, (int)offset).Count((byte)'\n') + 1;

static bool IsNamed(string name, string[] candidates) =>
    candidates.Contains(name, StringComparer.OrdinalIgnoreCase);

// Each sample is (file name, text, expected hits, expected errors: the ids that are not literal and everything the gate refuses);
// expected hits -1 means the file is not one the gate reads.
int SelfTest()
{
    (string Name, string Text, int Hits, int Errors)[] samples =
    [
        (
            "a.csproj",
            "<Project><PackageReference Include=\"FluentAssertions\" Version=\"8\" /></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project>\n<PackageReference\n  Include=\"FluentAssertions\"\n  Version=\"8\"\n/>\n</Project>",
            1,
            0
        ),
        ("a.csproj", "<PackageReference Include=\"TUnit;fluentassertions\" />", 1, 0),
        ("a.csproj", "<PackageReference Include=\"FluentAssertions.Json\" Version=\"8\" />", 1, 0),
        ("a.csproj", "<PackageReference Include='FluentAssertions' />", 1, 0),
        ("a.csproj", "<PackageReference Include=\"JsonSchema.Net\" Version=\"9.7.0\" />", 1, 0),
        ("a.csproj", "<PackageReference Include=\"JsonPointer.Net\" Version=\"7.1.0\" />", 1, 0),
        ("a.csproj", "<PackageReference Include=\"Json.More.Net\" Version=\"3.1.0\" />", 1, 0),
        (
            "a.csproj",
            "<PackageReference Include=\"Corvus.Text.Json\" Version=\"[5.8.14]\" />",
            0,
            0
        ),
        ("a.csproj", "<PackageReference Update=\"FluentAssertions\" Version=\"8\" />", 1, 0),
        ("a.fsproj", "<PackageReference Include=\"FluentAssertions\" />", 1, 0),
        ("a.vbproj", "<PackageReference Include=\"FluentAssertions\" />", 1, 0),
        ("a.sqlproj", "<Project><PackageReference Include=\"FluentAssertions\" /></Project>", 1, 0),
        (
            "Directory.Packages.props",
            "<PackageVersion Include=\"FluentAssertions\" Version=\"8\" />",
            1,
            0
        ),
        (
            "Directory.Build.targets",
            "<GlobalPackageReference Include=\"FluentAssertions\" Version=\"8\" />",
            1,
            0
        ),
        (
            "shared.projitems",
            "<Project><PackageReference Include=\"FluentAssertions\" /></Project>",
            1,
            0
        ),
        (
            "shared.shproj",
            "<Project><PackageReference Include=\"FluentAssertions\" /></Project>",
            1,
            0
        ),
        // a project file by its root element, whatever it is called (an Import names any file)
        (
            "a.csproj.user",
            "<Project><PackageReference Include=\"FluentAssertions\" /></Project>",
            1,
            0
        ),
        (
            "shared.xml",
            "<?xml version=\"1.0\"?>\n<!-- a comment -->\n<Project><PackageReference Include=\"FluentAssertions\" /></Project>",
            1,
            0
        ),
        // not a project: another root element, or a Project that is not the root
        ("notes.xml", "<Root><PackageReference Include=\"FluentAssertions\" /></Root>", -1, 0),
        (
            "notes.md",
            "text\n<Project><PackageReference Include=\"FluentAssertions\" /></Project>",
            -1,
            0
        ),
        (
            "notes.xml",
            "<ProjectX><PackageReference Include=\"FluentAssertions\" /></ProjectX>",
            -1,
            0
        ),
        (
            "packages.lock.json",
            "{\n \"dependencies\": {\n  \"net11.0\": {\n   \"FluentAssertions\": { \"type\": \"Direct\" }\n  }\n }\n}",
            1,
            0
        ),
        (
            "Packages.Lock.Json",
            "{ \"dependencies\": { \"net11.0\": { \"Fluent\\u0041ssertions\": { \"type\": \"Direct\" } } } }",
            1,
            0
        ),
        (
            "packages.lock.json",
            "{ \"dependencies\": { \"TUnit\": { \"type\": \"Direct\" } } }",
            0,
            0
        ),
        ("tool.cs", "#!/usr/bin/env dotnet\n#:package FluentAssertions@8.0.0\nreturn 0;", 1, 0),
        ("tool.cs", "#:sdk FluentAssertions@8.0.0\nreturn 0;", 1, 0),
        ("tool.cs", "#:PACKAGE FluentAssertions@8.0.0\nreturn 0;", 1, 0),
        ("tool.cs", "#:sdk Microsoft.NET.Sdk.Web\n#:property LangVersion=preview\nreturn 0;", 0, 0),
        ("tool.cs", "#:package TUnit@1.76.45\nvar text = \"#:package FluentAssertions\";", 0, 1),
        ("tool.cs", "#:package Fluent$(X)@1\nreturn 0;", 0, 1),
        // a ">" inside an attribute value, before the Include attribute
        (
            "a.csproj",
            "<Project>\n  <ItemGroup>\n    <PackageReference Condition=\"$(A) > 1\" Include=\"FluentAssertions\" Version=\"8\" />\n  </ItemGroup>\n</Project>",
            1,
            0
        ),
        (
            "Build.proj",
            "<Project><PackageReference Include=\"JsonSchema.Net\" Version=\"9\" /></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><PackageDownload Include=\"Json.More.Net\" Version=\"[3.0.0]\" /></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><packagereference include=\"FluentAssertions\" version=\"8\" /></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"><PackageReference Include=\"FluentAssertions\" /></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><PackageReference Include=\"&#70;luentAssertions\" /></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project>\n<!-- <PackageReference Include=\"FluentAssertions\" /> -->\n</Project>",
            0,
            0
        ),
        // an id MSBuild would evaluate is not read as written: an error, not a clean file
        ("a.csproj", "<Project><PackageReference Include=\"Fluent*\" /></Project>", 0, 1),
        (
            "a.csproj",
            "<Project><PackageReference Include=\"%46luentAssertions\" /></Project>",
            0,
            1
        ),
        ("a.csproj", "<Project><PackageReference Include=\"$(Id)\" /></Project>", 0, 1),
        ("a.csproj", "<Project><PackageReference Include=\"@(Ids)\" /></Project>", 0, 1),
        ("a.csproj", "<Project><PackageReference Include=\"Fluent?ssertions\" /></Project>", 0, 1),
        ("a.csproj", "<Project><PackageReference Update=\"*\" /></Project>", 0, 1),
        ("a.csproj", "<Project><PackageReference Include=\"TUnit;Fluent$(X)\" /></Project>", 0, 1),
        // the SDKs a project names
        ("a.csproj", "<Project Sdk=\"FluentAssertions/8.0.0\"></Project>", 1, 0),
        ("a.csproj", "<Project Sdk=\"Microsoft.NET.Sdk;JsonSchema.Net/9\"></Project>", 1, 0),
        ("a.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>", 0, 0),
        (
            "a.targets",
            "<Project><Import Project=\"x.props\" Sdk=\"Json.More.Net\" /></Project>",
            1,
            0
        ),
        ("a.targets", "<Project><Sdk Name=\"JsonPointer.Net\" Version=\"7\" /></Project>", 1, 0),
        ("a.csproj", "<Project Sdk=\"$(Sdk)\"></Project>", 0, 1),
        // the packs an item names (patterns are legal there)
        (
            "a.targets",
            "<Project><ItemGroup><KnownFrameworkReference Include=\"Microsoft.NETCore.App\" TargetingPackName=\"FluentAssertions.Ref\" /></ItemGroup></Project>",
            1,
            0
        ),
        (
            "a.targets",
            "<Project><ItemGroup><KnownRuntimePack Include=\"X\"><RuntimePackNamePatterns>Json.More.Net.**RID**</RuntimePackNamePatterns></KnownRuntimePack></ItemGroup></Project>",
            1,
            0
        ),
        (
            "a.targets",
            "<Project><ItemGroup><KnownRuntimePack Include=\"Microsoft.NETCore.App\" RuntimePackNamePatterns=\"Microsoft.NETCore.App.Runtime.**RID**\" /></ItemGroup></Project>",
            0,
            0
        ),
        // packages.config, global.json, the tool manifest
        (
            "packages.config",
            "<packages><package id=\"FluentAssertions\" version=\"8\" /></packages>",
            1,
            0
        ),
        ("packages.config", "<packages><package id=\"TUnit\" version=\"1\" /></packages>", 0, 0),
        (
            "global.json",
            "{ \"sdk\": { \"version\": \"11.0.100\" }, \"msbuild-sdks\": { \"FluentAssertions\": \"8\" } }",
            1,
            0
        ),
        (
            "global.json",
            "{ \"sdk\": { \"FluentAssertions\": \"11.0.100\" }, \"msbuild-sdks\": { \"Microsoft.Build.Traversal\": \"4\" } }",
            0,
            0
        ),
        (
            ".config/dotnet-tools.json",
            "{ \"version\": 1, \"tools\": { \"fluentassertions.tool\": { \"version\": \"1\", \"commands\": [\"x\"] } } }",
            1,
            0
        ),
        (
            ".config/dotnet-tools.json",
            "{ \"version\": 1, \"tools\": { \"csharpier\": { \"version\": \"1\", \"commands\": [\"csharpier\"] } } }",
            0,
            0
        ),
        // the directives of a file-based app end their line as C# does, and may start with any white space
        ("tool.cs", "#!/usr/bin/env dotnet\r#:package FluentAssertions@8.0.0\rreturn 0;", 1, 0),
        ("tool.cs", "x\u2028#:package FluentAssertions@8.0.0", 1, 0),
        ("tool.cs", "\u00A0#:package FluentAssertions@8.0.0", 1, 0),
        ("tool.cs", "#:property LangVersion=preview\n#:project ../a/a.csproj\nreturn 0;", 0, 0),
        ("tool.cs", "#:include other.cs\nreturn 0;", 0, 1),
        ("tool.cs", "#:package\nreturn 0;", 0, 1),
        // an MSBuild file whatever its name, a DTD that is ignored by the sniff and refused when read, a namespace prefix
        (
            "build/refs.cs",
            "<Project><PackageReference Include=\"FluentAssertions\" /></Project>",
            1,
            0
        ),
        (
            "a.xml",
            "<m:Project xmlns:m=\"http://schemas.microsoft.com/developer/msbuild/2003\"><m:PackageReference Include=\"FluentAssertions\" /></m:Project>",
            1,
            0
        ),
        ("index.html", "<!DOCTYPE html>\n<html><head></head></html>", -1, 0),
        // NuGet names more files than packages.config and packages.lock.json
        (
            "packages.Tool.config",
            "<packages><package id=\"FluentAssertions\" version=\"8\" /></packages>",
            1,
            0
        ),
        (
            "packages.Tool.lock.json",
            "{ \"dependencies\": { \"net11.0\": { \"FluentAssertions\": { \"type\": \"Direct\" } } } }",
            1,
            0
        ),
        (
            "a.nuspec",
            "<package><metadata><dependencies><dependency id=\"FluentAssertions\" version=\"8\" /></dependencies></metadata></package>",
            1,
            0
        ),
        (
            "a.nuspec",
            "<package><metadata><dependencies><dependency id=\"TUnit\" version=\"1\" /></dependencies></metadata></package>",
            0,
            0
        ),
        // a pack name may be a pattern, but not a property
        (
            "a.targets",
            "<Project><ItemGroup><KnownFrameworkReference Include=\"X\" TargetingPackName=\"$(P)\" /></ItemGroup></Project>",
            0,
            1
        ),
        // what moves or surrounds the restore cannot be read by the gate
        (
            "a.csproj",
            "<Project><PropertyGroup><MSBuildProjectExtensionsPath>x/</MSBuildProjectExtensionsPath></PropertyGroup></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><PropertyGroup><ProjectAssetsFile>x.json</ProjectAssetsFile></PropertyGroup></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\" AfterTargets=\"Restore\" /></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\" BeforeTargets=\"CollectPackageReferences\" /></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\" AfterTargets=\"Build\" /></Project>",
            0,
            0
        ),
        (
            "a.targets",
            "<Project><Target Name=\"PackTaskAssemblies\" AfterTargets=\"ResolveLockFileAnalyzers\" BeforeTargets=\"CoreCompile\" /></Project>",
            0,
            0
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><CreateItem Include=\"FluentAssertions\"><Output TaskParameter=\"Include\" ItemName=\"PackageReference\" /></CreateItem></Target></Project>",
            0,
            1
        ),
        // the names of the members of global.json and the tool manifest, in any letter case, with comments and a trailing comma
        ("global.json", "{ \"MSBuild-SDKs\": { \"FluentAssertions\": \"8\" } }", 1, 0),
        (
            "global.json",
            "{\n // the SDKs\n \"msbuild-sdks\": { \"FluentAssertions\": \"8\", }\n}",
            1,
            0
        ),
        (
            ".config/dotnet-tools.json",
            "{ \"Tools\": { \"fluentassertions.tool\": { \"version\": \"1\" } } }",
            1,
            0
        ),
        // a target may hook the build and nothing the restore runs; InitialTargets runs before every target
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\" BeforeTargets=\"CollectPackageDownloads\" /></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\" AfterTargets=\"Build;Other\" /></Project>",
            0,
            1
        ),
        ("a.csproj", "<Project InitialTargets=\"X\"></Project>", 0, 1),
        (
            "a.targets",
            "<Project><Target Name=\"PackTaskAssemblies\" AfterTargets=\"Build;ResolveLockFileAnalyzers\" BeforeTargets=\"CoreCompile\" /></Project>",
            0,
            0
        ),
        // a tracked response file is refused whatever it holds: MSBuild reads it before the project
        ("Directory.Build.rsp", "-maxcpucount\n-verbosity:minimal\n", 0, 1),
        ("a.rsp", "@other.rsp\n", 0, 1),
        // a tool reference restores a package by a name written plainly; an assembly path is read as a literal
        (
            "a.csproj",
            "<Project><ItemGroup><DotNetCliToolReference Include=\"FluentAssertions\" Version=\"8.0.0\" /></ItemGroup></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><ItemGroup><Reference Include=\"X\" HintPath=\"$(NuGetPackageRoot)$(P)\" /></ItemGroup></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><ItemGroup><Analyzer Remove=\"@(Analyzer)\" /></ItemGroup></Project>",
            0,
            0
        ),
        (
            "a.csproj",
            "<Project><PropertyGroup><UseArtifactsOutput>true</UseArtifactsOutput><ArtifactsPath>/tmp/a</ArtifactsPath></PropertyGroup></Project>",
            0,
            2
        ),
        (
            "a.csproj",
            "<Project><PropertyGroup><CscToolExe>run.sh</CscToolExe></PropertyGroup></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><WriteLinesToFile File=\"g.csproj\" Lines=\"x\" /></Target></Project>",
            0,
            1
        ),
        (
            "nuget.config",
            "<configuration><config><add key=\"globalPackagesFolder\" value=\"pk\" /></config></configuration>",
            0,
            1
        ),
        (
            "nuget.config",
            "<configuration><fallbackPackageFolders><add key=\"f\" value=\"./vendor\" /></fallbackPackageFolders></configuration>",
            0,
            1
        ),
        // a nested build: Build and Publish only, and no property that moves the restore
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><MSBuild Projects=\"a.csproj\" Targets=\"Publish\" /></Target></Project>",
            0,
            0
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><MSBuild Projects=\"a.csproj\" Targets=\"Restore\" Properties=\"RestoreSources=https://example.org/v3/index.json\" /></Target></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><MSBuild Projects=\"a.csproj\" Targets=\"Build\" Properties=\"RestoreSources=x\" /></Target></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><MSBuild Projects=\"a.csproj\" Targets=\"$(T)\" /></Target></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><CallTarget Targets=\"Restore\" /></Target></Project>",
            0,
            1
        ),
        // what a restore may fetch or run without a package id the gate can read
        ("a.csproj", "<Project><Target Name=\"Restore\" /></Project>", 0, 1),
        ("a.csproj", "<Project><Target Name=\"PackTaskAssemblies\" /></Project>", 0, 0),
        ("a.csproj", "<Project TreatAsLocalProperty=\"X\" />", 0, 1),
        ("a.csproj", "<Project Sdk=\"Other.Sdk\" />", 0, 1),
        ("a.targets", "<Project><Sdk Name=\"Other.Sdk\" /></Project>", 0, 1),
        ("a.csproj", "<Project><Import Project=\"x.props\" Sdk=\"Other.Sdk\" /></Project>", 0, 1),
        (
            "a.csproj",
            "<Project><PropertyGroup><RestoreSources>x</RestoreSources></PropertyGroup></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><PropertyGroup><RestoreConfigFile>x.config</RestoreConfigFile></PropertyGroup></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><DownloadFile SourceUrl=\"x\" DestinationFolder=\"y\" /></Target></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><Unzip SourceFiles=\"x\" DestinationFolder=\"y\" /></Target></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><Exec Command=\"x\" /></Target></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><UsingTask TaskName=\"T\" TaskFactory=\"RoslynCodeTaskFactory\" AssemblyFile=\"x\" /></Project>",
            0,
            1
        ),
        (
            "a.csproj",
            "<Project><Target Name=\"PackTaskAssemblies\"><CreateItem Include=\"x\"><Output TaskParameter=\"Include\" ItemName=\"$(Items)\" /></CreateItem></Target></Project>",
            0,
            1
        ),
        // an assembly named like a banned package is a vendored package
        (
            "a.csproj",
            "<Project><ItemGroup><Reference Include=\"FluentAssertions, Version=8.0.0\" /></ItemGroup></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><ItemGroup><Reference Include=\"x\"><HintPath>..\\libs\\FluentAssertions.dll</HintPath></Reference></ItemGroup></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><ItemGroup><Analyzer Include=\"libs/FluentAssertions.dll\" /></ItemGroup></Project>",
            1,
            0
        ),
        (
            "a.csproj",
            "<Project><ItemGroup><Reference Include=\"System.Xml\" /></ItemGroup></Project>",
            0,
            0
        ),
        // NuGet.config: only nuget.org
        (
            "NuGet.Config",
            "<configuration><packageSources><clear /><add key=\"n\" value=\"https://api.nuget.org/v3/index.json\" /></packageSources></configuration>",
            0,
            0
        ),
        (
            "nuget.config",
            "<configuration><packageSources><add key=\"o\" value=\"https://example.org/v3/index.json\" /></packageSources></configuration>",
            0,
            1
        ),
        // `#` and `:` with white space between, and the directives that move the restore or name another SDK
        ("tool.cs", "# :package FluentAssertions@8.0.0\nreturn 0;", 1, 0),
        ("tool.cs", "#:sdk Other.Sdk\nreturn 0;", 0, 1),
        ("tool.cs", "#:property RestoreSources=https://example.org\nreturn 0;", 0, 1),
    ];
    // a file the gate reads that is not well-formed is an error of the gate, never a clean file
    (string Name, string Text)[] unreadable =
    [
        ("a.csproj", "<Project><PackageReference Include=\"FluentAssertions\"></Project>"),
        ("a.props", "<!DOCTYPE Project [<!ENTITY e \"FluentAssertions\">]><Project />"),
        ("a.projitems", "<Project><PackageReference Include=\"FluentAssertions\"></Project>"),
        ("shared.config", "<Project><PackageReference Include=\"FluentAssertions\"></Project>"),
        ("packages.lock.json", "{ \"dependencies\": { \"FluentAssertions\": "),
        ("global.json", "{ \"msbuild-sdks\": { \"FluentAssertions\": "),
        ("packages.config", "<packages><package id=\"FluentAssertions\"></packages>"),
        (
            "shared.xml",
            "<!DOCTYPE Project>\n<Project><PackageReference Include=\"FluentAssertions\" /></Project>"
        ),
        ("packages.lock.json", "{ \"dependencies\": { \"\\ud800\": { } } }"),
    ];
    var failures = 0;
    foreach (var (name, text, expectedHits, expectedErrors) in samples)
    {
        var kind = KindOf(name, text);
        if (expectedHits < 0)
        {
            if (kind is not null)
            {
                Console.WriteLine(
                    $"self-test: {name} is read by the gate and is no project file: {text.ReplaceLineEndings(" ")}"
                );
                failures++;
            }

            continue;
        }

        if (kind is null)
        {
            Console.WriteLine(
                $"self-test: {name} is not read by the gate: {text.ReplaceLineEndings(" ")}"
            );
            failures++;
            continue;
        }

        var problems = PackageProblems(kind.Value, text).ToList();
        var foundHits = problems.Count(p => p.Kind == ProblemKind.Banned);
        var foundErrors = problems.Count(p => p.Kind != ProblemKind.Banned);
        if (foundHits != expectedHits || foundErrors != expectedErrors)
        {
            Console.WriteLine(
                $"self-test: {name} expected {expectedHits} hit(s) and {expectedErrors} error(s), found {foundHits} and {foundErrors}: {text.ReplaceLineEndings(" ")}"
            );
            failures++;
        }
    }

    foreach (var (name, text) in unreadable)
    {
        // a file the gate does not read is not an unreadable file: it must be a kind first
        if (KindOf(name, text) is not { } unreadableKind)
        {
            Console.WriteLine(
                $"self-test: {name} is not read by the gate: {text.ReplaceLineEndings(" ")}"
            );
            failures++;
            continue;
        }

        try
        {
            _ = PackageProblems(unreadableKind, text).ToList();
            Console.WriteLine(
                $"self-test: {name} expected a read error, found none: {text.ReplaceLineEndings(" ")}"
            );
            failures++;
        }
        catch (Exception e) when (e is XmlException or JsonException or InvalidOperationException)
        {
            // the expected outcome: the gate reports the file as unreadable
        }
    }

    // the line a hit is reported at
    var located = PackageProblems(
            FileKind.Xml,
            "<Project>\n  <ItemGroup>\n    <PackageReference\n      Include=\"FluentAssertions\" />\n  </ItemGroup>\n</Project>"
        )
        .Single();
    if (located.Line != 4)
    {
        Console.WriteLine($"self-test: a hit is reported at line {located.Line}, expected 4");
        failures++;
    }

    // the restored graph: every library, direct or transitive
    (string Text, int Hits)[] graphs =
    [
        (
            "{ \"version\": 3, \"libraries\": { \"TUnit/1.0.0\": { \"type\": \"package\" }, \"FluentAssertions/8.0.0\": { \"type\": \"package\" } } }",
            1
        ),
        (
            "{ \"version\": 3, \"libraries\": { \"TUnit/1.0.0\": { \"type\": \"package\" } }, \"targets\": { \"net11.0\": { \"FluentAssertions/8.0.0\": { } } } }",
            0
        ),
        (
            "{ \"version\": 3, \"libraries\": { \"Json.More.Net/3.1.0\": { }, \"JsonPointer.Net/7.1.0\": { } } }",
            2
        ),
        ("{ \"version\": 3, \"libraries\": { } }", 0),
        (
            "{ \"version\": 3, \"libraries\": { }, \"project\": { \"frameworks\": { \"net11.0\": { \"downloadDependencies\": [ { \"name\": \"FluentAssertions\", \"version\": \"[8.0.0, )\" }, { \"name\": \"TUnit\", \"version\": \"[1.0.0, )\" } ] } } } }",
            1
        ),
        // a package that carries an assembly named like a banned one
        (
            "{ \"version\": 3, \"libraries\": { \"TUnit/1.0.0\": { \"type\": \"package\", \"files\": [ \"lib/net8.0/FluentAssertions.dll\", \"lib/net8.0/TUnit.dll\" ] } } }",
            1
        ),
    ];
    foreach (var (text, expected) in graphs)
    {
        var found = RestoredProblems(text).Count();
        if (found != expected)
        {
            Console.WriteLine(
                $"self-test: restored graph expected {expected} hit(s), found {found}: {text}"
            );
            failures++;
        }
    }

    try
    {
        _ = RestoredProblems("{ \"version\": 3 }").ToList();
        Console.WriteLine(
            "self-test: a JSON file without libraries was taken for a restore assets file"
        );
        failures++;
    }
    catch (InvalidDataException)
    {
        // the expected outcome: an assets file always holds its libraries
    }

    // a link is read as the file it points to: inside the repository it is that file, outside it is refused
    var outside = Path.Combine(
        Path.GetPathRoot(Directory.GetCurrentDirectory()) ?? string.Empty,
        "outside",
        "file.txt"
    );
    (string Link, string Target, bool Inside)[] links =
    [
        (Path.Combine("a", "b.txt"), Path.Combine("..", "c.txt"), true),
        (Path.Combine("a", "b.txt"), "c.txt", true),
        (Path.Combine("a", "b.txt"), Path.Combine("..", "..", "c.txt"), false),
        (Path.Combine("a", "b.txt"), outside, false),
    ];
    foreach (var (link, target, inside) in links)
    {
        if (PointsInside(link, target) != inside)
        {
            Console.WriteLine(
                $"self-test: the link {link} to {target} is {(inside ? "inside" : "outside")} the repository"
            );
            failures++;
        }
    }

    // the bytes of a file decode as the tools that read it decode them
    var project = "<Project><PackageReference Include=\"FluentAssertions\" /></Project>";
    (string Case, byte[] Bytes, string? Expected)[] decodings =
    [
        ("UTF-8", Encoding.UTF8.GetBytes(project), project),
        (
            "UTF-8 with a byte order mark",
            [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(project)],
            project
        ),
        (
            "UTF-16 with a byte order mark",
            [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(project)],
            project
        ),
        (
            "UTF-16 big-endian with a byte order mark",
            [
                .. Encoding.BigEndianUnicode.GetPreamble(),
                .. Encoding.BigEndianUnicode.GetBytes(project),
            ],
            project
        ),
        ("UTF-16 without a byte order mark", Encoding.Unicode.GetBytes(project), project),
        (
            "UTF-16 big-endian without a byte order mark",
            Encoding.BigEndianUnicode.GetBytes(project),
            project
        ),
        ("UTF-32 without a byte order mark", Encoding.UTF32.GetBytes(project), project),
        (
            "UTF-32 big-endian without a byte order mark",
            new UTF32Encoding(bigEndian: true, byteOrderMark: false).GetBytes(project),
            project
        ),
        (
            "UTF-32 with a byte order mark",
            [.. Encoding.UTF32.GetPreamble(), .. Encoding.UTF32.GetBytes(project)],
            project
        ),
        ("a file with NUL bytes", [0x41, 0, 0, 0x42, 0xFF], null),
    ];
    foreach (var (decoding, bytes, expected) in decodings)
    {
        if (DecodeText(bytes) != expected)
        {
            Console.WriteLine($"self-test: {decoding} did not decode as expected");
            failures++;
        }
    }

    // a project saved as UTF-16 is read: through the decoding, the kind and the problems
    var utf16 = DecodeText([
        .. Encoding.Unicode.GetPreamble(),
        .. Encoding.Unicode.GetBytes(project),
    ]);
    if (
        utf16 is null
        || KindOf("a.csproj", utf16) is not { } utf16Kind
        || PackageProblems(utf16Kind, utf16).Count(p => p.Kind == ProblemKind.Banned) != 1
    )
    {
        Console.WriteLine("self-test: a project saved as UTF-16 was not read");
        failures++;
    }

    // the file names the gate reads and the ones it does not
    string[] otherFiles = ["README.md", "a.json", "a.csproj.user.txt"];
    foreach (var otherFile in otherFiles)
    {
        if (KindOf(otherFile, string.Empty) is not null)
        {
            Console.WriteLine($"self-test: {otherFile} is read by the gate and is no project file");
            failures++;
        }
    }

    failures += EndToEnd();
    Console.WriteLine(
        failures == 0
            ? $"self-test: ok ({samples.Length + unreadable.Length + graphs.Length + decodings.Length} samples, end to end)"
            : $"self-test: {failures} failure(s)"
    );
    return failures == 0 ? 0 : 1;
}

// This script over temporary repositories: the exit code of each outcome, the reported line, and that an
// unreadable file does not hide the hits of the terms scan. Each case is one run of the real script, from the
// directory named (empty: the root). A file name that starts with `utf16:` is written as UTF-16 with a byte order
// mark and one that starts with `bom:` as UTF-8 with one. Restore assets files are not tracked, as in a repository, unless the
// file name starts with `tracked:`; a directory that starts with `locked:` cannot be read once the files are tracked (not on Windows,
// and not as a user who may read anything).
int EndToEnd()
{
    var script = AppContext.GetData("EntryPointFilePath") as string;
    if (script is null)
    {
        Console.Error.WriteLine(
            "self-test: the path of this script is not known (run it with `dotnet Scripts/BannedTerms.cs`)"
        );
        return 1;
    }

    const string TermsPattern = "forbiddenword";
    const string BannedProject =
        "<Project><PackageReference Include=\"FluentAssertions\" /></Project>";
    const string EmptyProject = "<Project />";
    var restoredPath = Path.Combine("obj", "project.assets.json");
    (
        string Case,
        string From,
        string Mode,
        string? Terms,
        int ExitCode,
        string[] Output,
        (string Name, string Text)[] Files
    )[] cases =
    [
        (
            "a clean tree",
            "",
            "packages",
            null,
            0,
            ["banned-packages: ok"],
            [("a.csproj", "<Project>\n  <PackageReference Include=\"TUnit\" />\n</Project>")]
        ),
        (
            "a hit is reported with the file and the line",
            "",
            "packages",
            null,
            1,
            ["bad.csproj:3: banned package", "banned-packages: 1 hit(s)"],
            [
                (
                    "bad.csproj",
                    "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"FluentAssertions\" />\n  </ItemGroup>\n</Project>"
                ),
            ]
        ),
        (
            "a project file that is not well-formed is exit 2",
            "",
            "packages",
            null,
            2,
            ["broken.csproj: could not be read"],
            [
                (
                    "broken.csproj",
                    "<Project><PackageReference Include=\"FluentAssertions\"></Project>"
                ),
            ]
        ),
        (
            "a project file that is no text is exit 2, not skipped",
            "",
            "packages",
            null,
            2,
            ["bad.csproj: could not be read"],
            [("bad.csproj", "\0\0\0 <Project />")]
        ),
        (
            "an id that is not literal is exit 2",
            "",
            "packages",
            null,
            2,
            ["a.csproj:1: package id 'Fluent*' is not a literal id"],
            [("a.csproj", "<Project><PackageReference Include=\"Fluent*\" /></Project>")]
        ),
        (
            "a property that moves the restore output is exit 2",
            "",
            "packages",
            null,
            2,
            ["a.csproj:1: 'BaseIntermediateOutputPath' moves the restore output"],
            [
                (
                    "a.csproj",
                    "<Project><PropertyGroup><BaseIntermediateOutputPath>.obj/</BaseIntermediateOutputPath></PropertyGroup></Project>"
                ),
            ]
        ),
        (
            "a target that hooks the restore is exit 2",
            "",
            "packages",
            null,
            2,
            [
                "a.csproj:1: a target that hooks anything but Build, CoreCompile or ResolveLockFileAnalyzers",
            ],
            [
                (
                    "a.csproj",
                    "<Project><Target Name=\"PackTaskAssemblies\" BeforeTargets=\"CollectPackageDownloads\" /></Project>"
                ),
            ]
        ),
        (
            "a tracked response file is exit 2",
            "",
            "packages",
            null,
            2,
            ["Directory.Build.rsp:1: a response file is read by MSBuild before the project"],
            [("Directory.Build.rsp", "-maxcpucount\n-p:MSBuildProjectExtensionsPath=/elsewhere/\n")]
        ),
        (
            "a tracked symbolic link to a file outside the repository is exit 2, and one that points inside it is read",
            "",
            "packages",
            null,
            2,
            ["out.txt: is a symbolic link to '../outside.txt', outside the repository"],
            [("link:out.txt", "../outside.txt"), ("link:in.txt", "real.txt"), ("real.txt", "text")]
        ),
        (
            "a tracked binary is exit 2",
            "",
            "packages",
            null,
            2,
            ["lib/x.dll: a tracked binary may carry a package the gate cannot read"],
            [("lib/x.dll", "MZ")]
        ),
        (
            "a NuGet.config with another source is exit 2",
            "",
            "packages",
            null,
            2,
            ["nuget.config:1: a package source other than nuget.org"],
            [
                (
                    "nuget.config",
                    "<configuration><packageSources><add key=\"o\" value=\"https://example.org/v3/index.json\" /></packageSources></configuration>"
                ),
            ]
        ),
        (
            "a target that is not one of the repository's is exit 2",
            "",
            "packages",
            null,
            2,
            ["a.csproj:1: the target 'Restore' is not one this repository defines"],
            [("a.csproj", "<Project><Target Name=\"Restore\" /></Project>")]
        ),
        (
            "a directive with white space between # and : is read",
            "",
            "packages",
            null,
            1,
            ["tool.cs:1: banned package"],
            [("tool.cs", "# :package FluentAssertions@8.0.0\nreturn 0;")]
        ),
        (
            "a file with NUL bytes is scanned as Latin-1 and UTF-16, not passed over",
            "",
            "",
            TermsPattern,
            1,
            ["blob.bin:1: banned term"],
            [("blob.bin", "\0\0\0forbiddenword")]
        ),
        (
            "a DOCTYPE before the root of a file of another name is exit 2, not a file that is skipped",
            "",
            "packages",
            null,
            2,
            ["shared.xml: could not be read"],
            [
                (
                    "shared.xml",
                    "<!DOCTYPE Project>\n<Project><PackageReference Include=\"FluentAssertions\" /></Project>"
                ),
            ]
        ),
        (
            "a task output that adds package items is exit 2",
            "",
            "packages",
            null,
            2,
            ["a.csproj:1: a task output that adds 'PackageReference' items"],
            [
                (
                    "a.csproj",
                    "<Project><Target Name=\"PackTaskAssemblies\"><CreateItem Include=\"FluentAssertions\"><Output TaskParameter=\"Include\" ItemName=\"PackageReference\" /></CreateItem></Target></Project>"
                ),
            ]
        ),
        (
            "a hit is found from a subdirectory of the repository",
            Path.Combine("sub", "deeper"),
            "packages",
            null,
            1,
            ["Directory.Packages.props:1: banned package"],
            [
                ("Directory.Packages.props", BannedProject),
                (Path.Combine("sub", "deeper", "x.txt"), "x"),
            ]
        ),
        (
            "a project file saved as UTF-16 is read",
            "",
            "packages",
            null,
            1,
            ["bad.csproj:1: banned package"],
            [("utf16:bad.csproj", BannedProject)]
        ),
        (
            "a file-based app saved with a byte order mark is read",
            "",
            "packages",
            null,
            1,
            ["tool.cs:1: banned package"],
            [("bom:tool.cs", "#:package FluentAssertions@8.0.0\nreturn 0;")]
        ),
        (
            "an MSBuild file called .cs is read as one",
            "",
            "packages",
            null,
            1,
            ["build/refs.cs:1: banned package"],
            [("build/refs.cs", BannedProject)]
        ),
        (
            "a file that is not well-formed does not hide the term hits of the run",
            "",
            "",
            TermsPattern,
            2,
            [
                "broken.csproj: could not be read",
                "notes.txt:2: banned term",
                "banned-terms: 1 hit(s)",
            ],
            [
                ("broken.csproj", "<Project><PackageReference Include=\"TUnit\"></Project>"),
                ("notes.txt", "fine\nthe forbiddenword is here\n"),
            ]
        ),
        (
            "a term hit and a clean package check is exit 1",
            "",
            "",
            TermsPattern,
            1,
            ["notes.txt:1: banned term"],
            [("notes.txt", "forbiddenword\n")]
        ),
        (
            "a term in a file saved as UTF-16 is found",
            "",
            "",
            TermsPattern,
            1,
            ["notes.txt:1: banned term"],
            [("utf16:notes.txt", "forbiddenword\n")]
        ),
        (
            "an unset pattern is exit 2 and the package check still reports",
            "",
            "",
            null,
            2,
            ["bad.csproj:1: banned package", "banned-packages: 1 hit(s)"],
            [("bad.csproj", BannedProject)]
        ),
        (
            "a pattern that is not a regular expression is exit 2",
            "",
            "",
            "(",
            2,
            ["OT_BANNED_TERMS is not a regular expression"],
            [("a.csproj", EmptyProject)]
        ),
        (
            "a banned package in the restored graph is exit 1 with the file and the line",
            "",
            "restored",
            null,
            1,
            [
                Path.Combine(".", "obj", "project.assets.json")
                    + ":4: banned package FluentAssertions in the restored graph",
            ],
            [
                ("a.csproj", EmptyProject),
                (
                    restoredPath,
                    "{\n  \"version\": 3,\n  \"libraries\": {\n    \"FluentAssertions/8.0.0\": { }\n  }\n}"
                ),
            ]
        ),
        (
            "a restored graph without a banned package is exit 0",
            "",
            "restored",
            null,
            0,
            ["banned-packages (restored): ok (1 assets file(s))"],
            [
                ("a.csproj", EmptyProject),
                (restoredPath, "{ \"version\": 3, \"libraries\": { \"TUnit/1.0.0\": { } } }"),
            ]
        ),
        (
            "a banned package in an assets file of a hidden directory is found",
            "",
            "restored",
            null,
            1,
            [
                Path.Combine(".", ".hidden", "obj", "project.assets.json")
                    + ":2: banned package FluentAssertions in the restored graph",
            ],
            [
                ("a.csproj", EmptyProject),
                (restoredPath, "{ \"version\": 3, \"libraries\": { } }"),
                (
                    Path.Combine(".hidden", "obj", "project.assets.json"),
                    "{\n \"libraries\": { \"FluentAssertions/8.0.0\": { } }\n}"
                ),
            ]
        ),
        (
            "a banned package that is only downloaded is found",
            "",
            "restored",
            null,
            1,
            ["banned package FluentAssertions in the restored graph"],
            [
                ("a.csproj", EmptyProject),
                (
                    restoredPath,
                    "{ \"version\": 3, \"libraries\": { }, \"project\": { \"frameworks\": { \"net11.0\": { \"downloadDependencies\": [ { \"name\": \"FluentAssertions\", \"version\": \"[8.0.0, )\" } ] } } } }"
                ),
            ]
        ),
        (
            "a tracked assets file is not the output of this restore",
            "",
            "restored",
            null,
            2,
            ["a tracked assets file is not the output of this restore"],
            [
                ("a.csproj", EmptyProject),
                ("tracked:" + restoredPath, "{ \"version\": 3, \"libraries\": { } }"),
            ]
        ),
        (
            "a directory that cannot be listed is exit 2, not a crash",
            "",
            "restored",
            null,
            2,
            ["cannot list the assets files"],
            [
                ("a.csproj", EmptyProject),
                (restoredPath, "{ \"version\": 3, \"libraries\": { } }"),
                (Path.Combine("locked:private", "x.txt"), "x"),
            ]
        ),
        (
            "nothing restored is exit 2, not a clean run",
            "",
            "restored",
            null,
            2,
            ["no project.assets.json under the repository"],
            [("a.csproj", EmptyProject)]
        ),
        (
            "a tracked project that was not restored is exit 2",
            "",
            "restored",
            null,
            2,
            ["b/b.csproj: no "],
            [
                (Path.Combine("a", "a.csproj"), EmptyProject),
                (Path.Combine("a", restoredPath), "{ \"version\": 3, \"libraries\": { } }"),
                (Path.Combine("b", "b.csproj"), EmptyProject),
            ]
        ),
        (
            "an assets file that is not JSON is exit 2",
            "",
            "restored",
            null,
            2,
            ["could not be read as a restore assets file"],
            [("a.csproj", EmptyProject), (restoredPath, "{ \"version\": 3")]
        ),
        (
            "an assets file without libraries is exit 2",
            "",
            "restored",
            null,
            2,
            ["could not be read as a restore assets file", "this is not a restore assets file"],
            [("a.csproj", EmptyProject), (restoredPath, "{ \"version\": 3 }")]
        ),
    ];
    var globalJson = Path.Combine(
        Path.GetDirectoryName(Path.GetDirectoryName(script)) ?? string.Empty,
        "global.json"
    );
    var failures = 0;
    foreach (var (name, from, mode, terms, expectedExit, expectedOutput, files) in cases)
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bannedterms-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(directory);
        List<string> locked = [];
        List<(string Path, string Target)> links = [];
        try
        {
            // the SDK of the repository, so that the child runs on the SDK the gate runs on
            if (File.Exists(globalJson))
            {
                File.Copy(globalJson, Path.Combine(directory, "global.json"));
            }

            File.WriteAllText(Path.Combine(directory, ".gitignore"), "project.assets.json\n");
            var tracked = new List<string>();
            foreach (var (file, text) in files)
            {
                Encoding encoding = new UTF8Encoding(false);
                var target = file;
                if (file.StartsWith("utf16:", StringComparison.Ordinal))
                {
                    target = file["utf16:".Length..];
                    encoding = new UnicodeEncoding(false, true);
                }
                else if (file.StartsWith("bom:", StringComparison.Ordinal))
                {
                    target = file["bom:".Length..];
                    encoding = new UTF8Encoding(true);
                }
                else if (file.StartsWith("link:", StringComparison.Ordinal))
                {
                    // a symbolic link to the path in the text (not on Windows, where making one needs a privilege)
                    target = file["link:".Length..];
                    links.Add((target, text));
                    continue;
                }
                else if (file.StartsWith("tracked:", StringComparison.Ordinal))
                {
                    target = file["tracked:".Length..];
                    tracked.Add(target);
                }

                if (target.StartsWith("locked:", StringComparison.Ordinal))
                {
                    target = target["locked:".Length..];
                    locked.Add(Path.GetDirectoryName(Path.Combine(directory, target)) ?? directory);
                }

                var path = Path.Combine(directory, target);
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? directory);
                File.WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);
            }

            if (links.Count > 0 && OperatingSystem.IsWindows())
            {
                continue;
            }

            foreach (var (linkPath, linkTarget) in links)
            {
                var link = Path.Combine(directory, linkPath);
                Directory.CreateDirectory(Path.GetDirectoryName(link) ?? directory);
                File.CreateSymbolicLink(link, linkTarget);
            }

            // a directory that starts with a dot is hidden by its name on Unix and by an attribute on Windows
            if (OperatingSystem.IsWindows())
            {
                foreach (
                    var dot in Directory
                        .EnumerateDirectories(directory, ".*", SearchOption.AllDirectories)
                        .Where(d => !d.Contains(".git", StringComparison.Ordinal))
                )
                {
                    File.SetAttributes(dot, FileAttributes.Directory | FileAttributes.Hidden);
                }
            }

            var git = Run("git", ["init", "--quiet"], directory, null);
            var add = Run("git", ["add", "."], directory, null);
            foreach (var file in tracked)
            {
                add = Run("git", ["add", "--force", file], directory, null);
            }

            if (git.ExitCode != 0 || add.ExitCode != 0)
            {
                Console.WriteLine(
                    $"self-test: {name}: git could not prepare the repository: {git.Output}{add.Output}"
                );
                failures++;
                continue;
            }

            // a directory nobody may read: the gate must report it, not crash (not tested on Windows or as a user who may read anything)
            if (
                locked.Count > 0
                && (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
            )
            {
                continue;
            }

            foreach (var dir in locked)
            {
                File.SetUnixFileMode(dir, UnixFileMode.None);
            }

            string[] arguments = mode.Length == 0 ? [script] : [script, mode];
            var result = Run("dotnet", arguments, Path.Combine(directory, from), terms);
            var missing = expectedOutput
                .Where(o => !result.Output.Contains(o, StringComparison.Ordinal))
                .ToList();
            if (result.ExitCode != expectedExit || missing.Count > 0)
            {
                Console.WriteLine(
                    $"self-test: {name}: expected exit {expectedExit}, got {result.ExitCode}; missing output: {string.Join(" | ", missing)}; output was:\n{result.Output}"
                );
                failures++;
            }
        }
        finally
        {
            // a directory that was made unreadable is readable again, so that it can be listed and deleted
            if (!OperatingSystem.IsWindows())
            {
                foreach (var dir in locked)
                {
                    File.SetUnixFileMode(
                        dir,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    );
                }
            }

            // git writes its object files read-only, and Windows does not delete those
            foreach (
                var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            )
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    return failures;

    // One run of a child process in a directory; the pattern of the terms scan is set for the child only.
    static (int ExitCode, string Output) Run(
        string fileName,
        string[] arguments,
        string directory,
        string? terms
    )
    {
        var start = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // the temp repositories are read as the runner reads them: no GIT_* variable of the caller (GIT_DIR, GIT_INDEX_FILE,
        // GIT_WORK_TREE) points a child git elsewhere, and no configuration of the machine changes what it lists
        foreach (
            var key in start
                .Environment.Keys.Where(k =>
                    k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
                )
                .ToList()
        )
        {
            start.Environment.Remove(key);
        }

        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        start.Environment.Remove("OT_BANNED_TERMS");
        if (terms is not null)
        {
            start.Environment["OT_BANNED_TERMS"] = terms;
        }

        using var process =
            Process.Start(start)
            ?? throw new InvalidOperationException($"{fileName} could not be started");
        // the error output is read by the runtime as it arrives, so a child that fills either pipe does not block; WaitForExit
        // returns after the last line of it has been handled
        var error = new StringBuilder();
        process.ErrorDataReceived += (_, line) =>
        {
            lock (error)
            {
                error.AppendLine(line.Data);
            }
        };
        process.BeginErrorReadLine();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        lock (error)
        {
            return (process.ExitCode, output + error);
        }
    }
}

enum FileKind
{
    Xml,
    LockFile,
    GlobalJson,
    ToolManifest,
    FileBasedApp,
    ResponseFile,
    NuGetConfig,
}

enum ProblemKind
{
    /// <summary>The id is a banned package: a hit.</summary>
    Banned,

    /// <summary>The id is one MSBuild would evaluate: an error.</summary>
    NotLiteral,

    /// <summary>The file does something the gate cannot read past: an error.</summary>
    Refused,
}

enum Literal
{
    /// <summary>The id must be written as MSBuild reads it: no property, item list, wildcard or escape.</summary>
    Required,

    /// <summary>The id may be anything; it is only compared with the banned packages.</summary>
    NotRequired,

    /// <summary>A pack name: wildcards are legal there, a property or an escape is not.</summary>
    WildcardsAllowed,
}

// One thing the gate reports about a file: the 1-based line, what kind of thing it is, and the id (or the reason).
readonly record struct Problem(int Line, ProblemKind Kind, string Id);

// The names of the files of packages, as patterns known at compile time: a quantified part is followed by a literal, and a
// match that does not finish in 5 seconds throws.
internal static partial class FileNames
{
    [GeneratedRegex(
        @"^packages(\..+)?\.lock\.json$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 5000
    )]
    internal static partial Regex LockFile();

    [GeneratedRegex(
        @"^packages(\..+)?\.config$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 5000
    )]
    internal static partial Regex PackagesConfig();
}
