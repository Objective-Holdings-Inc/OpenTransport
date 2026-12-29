// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace VectorGen;

/// <summary>Deterministic writer of a vector file (2-space indent, LF, no timestamps).</summary>
internal static class CaseJson
{
    public static string WriteFile(string file, string status, IReadOnlyList<Case> cases)
    {
        using var stream = new MemoryStream();
        using (var w = Writer(stream))
        {
            w.WriteStartObject();
            w.WriteString("$schema", "./vectors.schema.json");
            w.WriteString("spec", "opentransport-vectors/1");
            w.WriteString("file", file);
            w.WriteString("status", status);
            w.WriteStartArray("cases");
            foreach (var c in cases)
            {
                WriteCase(w, c);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    public static Utf8JsonWriter Writer(Stream stream) =>
        new(
            stream,
            new JsonWriterOptions
            {
                Indented = true,
                IndentSize = 2,
                NewLine = "\n",
            }
        );

    private static void WriteCase(Utf8JsonWriter w, Case c)
    {
        w.WriteStartObject();
        w.WriteString("id", c.Id);
        w.WriteString("kind", c.Kind);
        if (c.Slot is not null)
        {
            w.WriteString("slot", c.Slot);
        }

        w.WriteString("expect", c.Expect);
        Strings(w, "rules", c.Rules);
        if (c.Groups.Count > 0)
        {
            Strings(w, "groups", c.Groups);
        }

        Optional(w, "status", c.Status);
        Optional(w, "openPoint", c.OpenPoint);
        if (c.Arith is { } a)
        {
            w.WriteString("op", a.Op);
            w.WriteStartArray("operands");
            foreach (var operand in a.Operands)
            {
                ValueJson.Write(w, operand);
            }

            w.WriteEndArray();
            if (a.Mode is not null)
            {
                w.WriteString("mode", a.Mode);
            }

            if (a.From is not null)
            {
                w.WriteString("from", a.From);
            }

            if (a.To is not null)
            {
                w.WriteString("to", a.To);
            }

            if (a.Result is not null)
            {
                w.WritePropertyName("result");
                ValueJson.Write(w, a.Result);
            }
        }

        if (c.Value is not null)
        {
            w.WritePropertyName("value");
            ValueJson.Write(w, c.Value);
        }

        if (c.FoldedValue is not null)
        {
            w.WritePropertyName("foldedValue");
            ValueJson.Write(w, c.FoldedValue);
        }

        Optional(w, "msgpack", c.MsgPack);
        Optional(w, "json", c.Json);
        Optional(w, "wire", c.Wire);
        Optional(w, "input", c.Input);
        Optional(w, "inputHex", c.InputHex);
        Optional(w, "reason", c.Reason);
        Strings(w, "checkedAgainst", c.CheckedAgainst);
        w.WriteEndObject();
    }

    private static void Optional(Utf8JsonWriter w, string name, string? value)
    {
        if (value is not null)
        {
            w.WriteString(name, value);
        }
    }

    private static void Strings(Utf8JsonWriter w, string name, IReadOnlyList<string> values)
    {
        w.WriteStartArray(name);
        foreach (var v in values)
        {
            w.WriteStringValue(v);
        }

        w.WriteEndArray();
    }
}
