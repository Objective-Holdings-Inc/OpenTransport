// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UriHoldCheck;
using VectorGen;

// urihold [--count N] [--seed S] [--result file]
//   Builds N texts of the grammar of number-text.md section 9 (every scheme name of iana-uri-schemes.txt that the grammar accepts,
//   the special names, the shapes, fuzzed authority forms) and checks that System.Uri, java.net.URI and Dart Uri hold each one by the
//   pass test of vectors/README.md. Then, for every exclusion of the grammar (a shape, a scheme name in three cases, a user name, a
//   percent-encoded host, a port above 65535), it shows what each platform did with sample texts, and it FAILS when no platform
//   fails on a sample: an exclusion without a platform that needs it is a reason to relax the grammar.
// Exit codes: 0 every platform held every text and every exclusion has evidence, 1 a text not held or an exclusion without
// evidence, 2 usage, or a platform that did not run.
var count = 1_000_000;
var seed = 20261207;
string? result = null;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--count" when i + 1 < args.Length:
            count = int.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        case "--seed" when i + 1 < args.Length:
            seed = int.Parse(args[++i], CultureInfo.InvariantCulture);
            break;
        case "--result" when i + 1 < args.Length:
            result = args[++i];
            break;
        default:
            Console.Error.WriteLine("usage: urihold [--count N] [--seed S] [--result file]");
            return 2;
    }
}

var root = Directory.GetCurrentDirectory();
while (root is not null && !File.Exists(Path.Combine(root, "spec", "slots.json")))
{
    root = Path.GetDirectoryName(root);
}

if (root is null)
{
    Console.Error.WriteLine("no spec/slots.json found above the working directory");
    return 2;
}

var work = Path.Combine(root, "artifacts", "urihold");
var report = new StringBuilder();
void Say(string line)
{
    Console.WriteLine(line);
    report.AppendLine(line);
}

var platforms = new (string Name, Func<IReadOnlyList<string>, IReadOnlyList<Held>> Run)[]
{
    ("dotnet", Holders.Dotnet),
    ("java", t => Holders.Java(root, work, t)),
    ("dart", t => Holders.Dart(root, work, t)),
};

try
{
    return Run();
}
catch (InvalidOperationException e)
{
    Console.Error.WriteLine("a platform did not run: " + e.Message);
    return 2;
}

int Run()
{
    Say(
        "platforms: "
            + string.Join(
                "; ",
                [
                    ".NET SDK " + Holders.VersionOf("dotnet", ["--version"], 0),
                    System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                    "java " + Holders.VersionOf("java", ["-version"], 0),
                    "dart " + Holders.VersionOf("dart", ["--version"], 0),
                ]
            )
    );
    var texts = Corpus.Build(root, count, seed);
    var names = Corpus.SchemeNames(root);
    var accepted = names.Count(n => UriText.IsUri(n + "://h/"));
    Say(
        $"urihold: {texts.Count} texts of the grammar, seed {seed}, {names.Count} scheme names ({accepted} accepted by the grammar, {names.Count - accepted} excluded and shown below)"
    );
    var failures = 0;
    foreach (var (name, run) in platforms)
    {
        var held = run(texts);
        var failed = new List<(string Text, string Reason)>();
        for (var i = 0; i < texts.Count; i++)
        {
            if (Holders.Verdict(name, Expected.Of(texts[i]), held[i]) is { } reason)
            {
                failed.Add((texts[i], reason));
            }
        }

        failures += failed.Count;
        Say($"{name}: {texts.Count - failed.Count} held, {failed.Count} not held");
        foreach (
            var group in failed
                .GroupBy(f =>
                    f.Text[..f.Text.IndexOf("://", StringComparison.Ordinal)].ToLowerInvariant()
                )
                .OrderByDescending(g => g.Count())
                .Take(25)
        )
        {
            var first = group.First();
            Say(
                $"  {group.Count()} x scheme {group.Key}: {first.Reason}, e.g. {(first.Text.Length > 80 ? first.Text[..80] + "..." : first.Text)}"
            );
        }
    }

    Say(string.Empty);
    Say(
        "Exclusions (outside the grammar): per sample text, each platform as built (+) or not (-), 'held' or the reasons the pass test fails"
    );
    foreach (var (label, samples) in Exclusions())
    {
        var seen = false;
        var lines = new List<string>();
        foreach (var sample in samples)
        {
            var cells = new List<string>();
            foreach (var (name, run) in platforms)
            {
                var held = run([sample])[0];
                var verdict = Holders.Verdict(name, Expected.Of(sample), held);
                seen |= verdict is not null;
                cells.Add(
                    name
                        + (held.Built ? "+" : "-")
                        + (verdict is null ? " held" : " (" + verdict + ")")
                );
            }

            var shown =
                sample.Length > 44
                    ? sample[..20]
                        + "..("
                        + sample.Length.ToString(CultureInfo.InvariantCulture)
                        + " bytes)"
                    : sample;
            lines.Add($"    {shown, -44} {string.Join(" | ", cells)}");
        }

        Say(
            $"  {label}: "
                + (seen ? "a platform fails" : "NO PLATFORM FAILS: the exclusion has no evidence")
        );
        foreach (var line in lines)
        {
            Say(line);
        }

        failures += seen ? 0 : 1;
    }

    Say(
        failures == 0
            ? "urihold: every platform held every text, every exclusion has evidence"
            : $"urihold: {failures} failure(s)"
    );
    if (result is not null)
    {
        File.WriteAllText(
            result,
            "# UriHoldCheck result\n\nThe output of `dotnet run --project tools/UriHoldCheck -- --count "
                + count.ToString(CultureInfo.InvariantCulture)
                + " --seed "
                + seed.ToString(CultureInfo.InvariantCulture)
                + "` (`vectors/README.md` says what the pass test is and what the lines below mean).\n\n```text\n"
                + report
                + "```\n"
        );
    }

    return failures == 0 ? 0 : 1;
}

// Every exclusion of the grammar with sample texts: the platforms must fail on at least one of them.
static IEnumerable<(string Label, string[] Samples)> Exclusions()
{
    yield return ("scheme of one character", ["a://b", "x://h:1/p", "A://B"]);
    yield return (
        "scheme of more than 1,024 characters (the limit of 64 is a choice of the grammar; .NET fails above 1,024)",
        [new string('a', 1024) + "://h/", new string('a', 1025) + "://h/"]
    );
    yield return ("empty port", ["ab://h:/", "x1://h:/p"]);
    yield return ("port above 65535", ["http://h:65536/", "ws://h:99999/"]);
    yield return ("user name", ["net.tcp://u@h/", "http://u@h/"]);
    yield return ("percent-encoded host", ["http://a%41/", "ftp://%41/"]);
    yield return ("underscore at the start of a host", ["net.tcp://_a/", "http://a_b/"]);
    yield return ("IPvFuture host", ["http://[v1.x]/", "ws://[V1.x]/"]);
    foreach (var name in UriText.ExcludedSchemes.Order(StringComparer.Ordinal))
    {
        var capitalized = char.ToUpperInvariant(name[0]) + name[1..];
        yield return (
            "scheme " + name + " (lower, upper and capitalized case)",
            [
                name + "://h/",
                name + "://h:1/p",
                name + "://[::1]/",
                name.ToUpperInvariant() + "://h:1/p",
                capitalized + "://h:1/p",
            ]
        );
    }
}
