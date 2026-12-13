// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace VectorGen;

/// <summary>Runs the independent cross-checks (Java, Node.js, C __float128) over the cases and records who confirmed each one.</summary>
internal static partial class Oracles
{
    /// <summary>The oldest JDK with <c>Float.floatToFloat16</c>, which the binary16 cross-check calls.</summary>
    private const int MIN_JDK_MAJOR = 20;

    private static readonly string[] JsonReasons =
    [
        "range",
        "non-canonical-text",
        "negative-zero",
        "too-long",
    ];

    /// <summary>Mismatches between an oracle and a case: these are findings.</summary>
    public static List<string> Run(string repoRoot, IReadOnlyDictionary<string, List<Case>> files)
    {
        var findings = new List<string>();
        var work = Path.Combine(repoRoot, "artifacts", "oracle");
        Directory.CreateDirectory(work);
        var all = files.Values.SelectMany(c => c).ToList();

        var java = new List<(Case Case, string Line, string Expected)>();
        var node = new List<(Case Case, string Line, string Expected)>();
        var quad = new List<(Case Case, string Line, string Expected)>();
        foreach (var c in all)
        {
            Collect(c, java, node, quad);
        }

        Confirm("java", Java(repoRoot, work, java), java, findings);
        Confirm("node", Node(repoRoot, work, node), node, findings);
        Confirm("c", Quad(repoRoot, work, quad), quad, findings);
        return findings;
    }

    private static string Line(string id, string kind, string mode, params string[] fields) =>
        string.Join('\t', [id, kind, mode, .. fields]);

    private static string H(string text) => Hex.OfText(text);

    private static string Expected(Case c, string oracle)
    {
        if (c.Expect == "refuse")
        {
            return "reason:" + c.Reason;
        }

        return c.Value switch
        {
            VInt i => "int:" + Big.Str(i.Value),
            VBits b when oracle == "java" && c.Kind == "binary16" => "value:" + Hex.Encode(b.Bytes),
            VBits b when oracle == "node" && c.Kind == "binary32" => "bits32:"
                + Hex.Encode(b.Bytes),
            VBits b => "bits:" + Hex.Encode(b.Bytes),
            VDec d => $"dec:{d.Sign},{Big.Str(d.Coefficient)},{d.Exponent}",
            _ => string.Empty,
        };
    }

    private static void Collect(
        Case c,
        List<(Case, string, string)> java,
        List<(Case, string, string)> node,
        List<(Case, string, string)> quad
    )
    {
        if (c.Arith is { } a)
        {
            {
                var expected =
                    c.Expect == "golden"
                        ? (
                            a.Result is VInt i
                                ? "int:" + Big.Str(i.Value)
                                : DecString((VDec)a.Result!)
                        )
                        : "reason:" + c.Reason;
                var operands = string.Join(
                    ';',
                    a.Operands.Select(o =>
                        o is VInt n ? "int:" + Big.Str(n.Value) : DecString((VDec)o)
                    )
                );
                java.Add(
                    (
                        c,
                        Line(
                            c.Id,
                            c.Kind,
                            "arith",
                            H(a.Op),
                            H(a.Op == "convert" ? a.From + ">" + a.To : a.Mode ?? string.Empty),
                            H(operands)
                        ),
                        expected
                    )
                );
            }

            return;
        }

        var kind = c.Kind;
        var isNumber = Kinds.IsInteger(kind) || Kinds.IsFloat(kind) || Kinds.IsDecimal(kind);
        if (isNumber && c.Slot is null)
        {
            string? token = null;
            if (c.Expect is "golden" && c.Json is not null)
            {
                token = c.Json;
            }
            else if (
                c.Expect is "refuse"
                && c.Wire == "json"
                && c.Input is not null
                && JsonReasons.Contains(c.Reason!, StringComparer.Ordinal)
            )
            {
                token = c.Input;
            }

            if (token is not null)
            {
                if (kind != "binary128")
                {
                    var javaOk = kind != "binary16" || c.Expect == "golden" || c.Reason == "range";
                    if (javaOk)
                    {
                        java.Add((c, Line(c.Id, kind, "read", H(token)), Expected(c, "java")));
                    }
                }

                var nodeKinds = Kinds.IsInteger(kind) || kind == "binary64" || kind == "binary32";
                var nodeOk = kind != "binary32" || c.Expect == "golden" || c.Reason == "range";
                if (nodeKinds && nodeOk)
                {
                    node.Add((c, Line(c.Id, kind, "read", H(token)), Expected(c, "node")));
                }

                if (kind == "binary128")
                {
                    quad.Add((c, Line(c.Id, kind, "read", H(token)), Expected(c, "c")));
                }
            }

            return;
        }

        if (kind == "string" && c.Slot is null && c.Expect != "write-refuse")
        {
            if (c.Expect == "golden" && c.Json is not null)
            {
                node.Add(
                    (
                        c,
                        Line(c.Id, kind, "string", Hex.OfText(c.Json)),
                        "text:" + Hex.OfText(((VText)c.Value!).Text)
                    )
                );
            }
            else if (
                c.Expect == "refuse"
                && c.Wire == "json"
                && c.Reason is "non-canonical-text" or "invalid-utf8"
            )
            {
                var bytes = c.InputHex ?? Hex.OfText(c.Input!);
                node.Add((c, Line(c.Id, kind, "string", bytes), "reason:" + c.Reason));
            }
        }

        if (UriOracleText(c) is { } uriText)
        {
            node.Add(
                (
                    c,
                    Line(c.Id, kind, "uri", uriText),
                    c.Expect == "golden" ? "uri:ok" : "reason:" + c.Reason
                )
            );
        }

        if (kind == "bytes" && c.Slot is null)
        {
            if (c.Expect == "golden" && c.Json is not null)
            {
                node.Add(
                    (
                        c,
                        Line(c.Id, kind, "base64", Hex.OfText(c.Json[1..^1])),
                        "bytes:" + Hex.Encode(((VBytes)c.Value!).Bytes)
                    )
                );
            }
            else if (c.Expect == "refuse" && c.Wire == "json" && c.Reason == "non-canonical-text")
            {
                string content;
                try
                {
                    content = JsonStrings.Read(
                        (JString)JsonParser.Parse(Utf8.Strict.GetBytes(c.Input!)).Root
                    );
                }
                catch (Refusal)
                {
                    // a non-canonical escape (OT-WIRE-028) is refused before the text is a base64 text: no oracle judges it
                    return;
                }

                node.Add(
                    (
                        c,
                        Line(c.Id, kind, "base64", Hex.OfText(content)),
                        "reason:non-canonical-text"
                    )
                );
            }
        }
    }

    /// <summary>
    /// The text of a uri slot, for the Node.js cross-check of the grammar of number-text.md section 9: the text of a golden, and the
    /// text of a refusal that the grammar or the bound decides. A refusal that an escape, an invalid byte or a header decides is not
    /// judged by the grammar, so it is not sent.
    /// </summary>
    private static string? UriOracleText(Case c)
    {
        if (c.Kind != "uri" || c.Slot is not null || c.Expect == "write-refuse")
        {
            return null;
        }

        if (c.Expect == "golden")
        {
            return ((VText)c.Value!).Text is { } text ? Hex.OfText(text) : null;
        }

        if (c.Reason is not ("non-canonical-text" or "too-long") || c.Input is null)
        {
            return null;
        }

        if (c.Wire == "json")
        {
            return c.Input.Contains('\\', StringComparison.Ordinal)
                ? null
                : Hex.OfText(c.Input[1..^1]);
        }

        var bytes = Hex.Decode(c.Input);
        var header = bytes[0] switch
        {
            <= 0xbf => 1,
            0xd9 => 2,
            0xda => 3,
            _ => 5,
        };
        return Hex.Encode(bytes.AsSpan(header));
    }

    private static string DecString(VDec d) =>
        $"dec:{d.Sign},{Big.Str(d.Coefficient)},{d.Exponent}";

    private static void Confirm(
        string oracle,
        Dictionary<string, string> verdicts,
        List<(Case Case, string Line, string Expected)> sent,
        List<string> findings
    )
    {
        foreach (var (c, _, expected) in sent)
        {
            if (!verdicts.TryGetValue(c.Id, out var verdict))
            {
                findings.Add($"{oracle}: no verdict for {c.Id}");
            }
            else if (verdict == "skip")
            {
                continue;
            }
            else if (verdict == expected)
            {
                if (!c.CheckedAgainst.Contains(oracle))
                {
                    c.CheckedAgainst.Add(oracle);
                }
            }
            else
            {
                findings.Add(
                    $"{oracle} disagrees on {c.Id}: expected {expected}, computed {verdict}"
                );
            }
        }
    }

    /// <summary>Builds and runs the binary16 cross-check with <c>javac</c> and <c>java</c> of JDK 20 or newer (<c>Float.floatToFloat16</c>).</summary>
    private static Dictionary<string, string> Java(
        string root,
        string work,
        List<(Case, string, string)> sent
    )
    {
        RequireJdk(RunTool("javac", ["-version"], root));
        var classes = Path.Combine(root, "artifacts", "java");
        Directory.CreateDirectory(classes);
        RunTool(
            "javac",
            ["-d", classes, Path.Combine(root, "tools", "VectorGen", "crosscheck", "Check.java")],
            root
        );
        return Exchange(
            work,
            "java",
            sent,
            (input, output) => RunTool("java", ["-cp", classes, "Check", input, output], root)
        );
    }

    /// <summary>
    /// Fails with a message that names the required JDK when the output of <c>javac -version</c> reports an older
    /// one (or none), instead of the compiler's own "cannot find symbol Float.floatToFloat16" from the cross-check.
    /// </summary>
    /// <exception cref="InvalidOperationException">The JDK is older than 20, or the output is not a version.</exception>
    internal static void RequireJdk(string javacVersionOutput)
    {
        var match = JavacVersion().Match(javacVersionOutput);
        var major = 0;
        if (match.Success)
        {
            major = int.Parse(match.Groups["major"].ValueSpan, CultureInfo.InvariantCulture);
            // "javac 1.8.0_292" is JDK 8: before JDK 9 the major version is the second number
            if (major == 1 && match.Groups["minor"].Success)
            {
                major = int.Parse(match.Groups["minor"].ValueSpan, CultureInfo.InvariantCulture);
            }
        }

        if (major < MIN_JDK_MAJOR)
        {
            throw new InvalidOperationException(
                $"the binary16 cross-check needs JDK {MIN_JDK_MAJOR} or newer (Float.floatToFloat16); "
                    + $"'javac -version' reported '{javacVersionOutput.Trim()}'. Install JDK {MIN_JDK_MAJOR} or newer and put its javac and java first on the path."
            );
        }
    }

    [GeneratedRegex(
        @"^javac (?<major>[0-9]{1,3})(?:\.(?<minor>[0-9]{1,3}))?",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex JavacVersion();

    private static Dictionary<string, string> Node(
        string root,
        string work,
        List<(Case, string, string)> sent
    ) =>
        Exchange(
            work,
            "node",
            sent,
            (input, output) =>
                RunTool(
                    "node",
                    [
                        Path.Combine(root, "tools", "VectorGen", "crosscheck", "check.mjs"),
                        input,
                        output,
                    ],
                    root
                )
        );

    /// <summary>
    /// Builds and runs the binary128 cross-check with GCC and libquadmath. The compiler is <c>gcc</c> on the path, or
    /// the program named by the <c>VECTORGEN_GCC</c> environment variable where the plain name is another compiler
    /// (on macOS <c>gcc</c> is Apple clang, which has no libquadmath; Homebrew installs GCC as <c>gcc-&lt;major&gt;</c>).
    /// </summary>
    private static Dictionary<string, string> Quad(
        string root,
        string work,
        List<(Case, string, string)> sent
    )
    {
        var exe = Path.Combine(root, "artifacts", "quad");
        RunTool(
            Environment.GetEnvironmentVariable("VECTORGEN_GCC") is { Length: > 0 } gcc
                ? gcc
                : "gcc",
            [
                "-O1",
                "-o",
                exe,
                Path.Combine(root, "tools", "VectorGen", "crosscheck", "quad.c"),
                "-lquadmath",
            ],
            root
        );
        return Exchange(work, "quad", sent, (input, output) => RunTool(exe, [input, output], root));
    }

    private static Dictionary<string, string> Exchange(
        string work,
        string name,
        List<(Case Case, string Line, string Expected)> sent,
        Action<string, string> run
    )
    {
        var input = Path.Combine(work, name + "-in.tsv");
        var output = Path.Combine(work, name + "-out.tsv");
        // The exchange format is LF-terminated lines on every OS; WriteAllLines would write CRLF on Windows.
        File.WriteAllText(input, string.Concat(sent.Select(s => s.Line + "\n")));
        run(input, output);
        return File.ReadAllLines(output)
            .Where(l => l.Length > 0)
            .Select(l => l.Split('\t'))
            .ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
    }

    /// <summary>Runs a tool to completion and returns what it wrote to standard output (a non-zero exit is a failure).</summary>
    private static string RunTool(
        string file,
        IReadOnlyList<string> arguments,
        string workingDirectory
    )
    {
        var info = new ProcessStartInfo(file)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process =
            Process.Start(info) ?? throw new InvalidOperationException("cannot start " + file);
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{file} failed with exit code {process.ExitCode}: {error.Result}"
            );
        }

        return output;
    }
}
