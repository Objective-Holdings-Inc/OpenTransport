// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;
using System.Linq;
using static VectorGen.Builder;

namespace VectorGen;

/// <summary>
/// wire.json: the refusals at the edges of the str, bin, array and map header formats (OT-WIRE-011). Each
/// holds a body of exactly the stated length behind a header one format wider than the shortest, so the
/// only fault is the header. The 65535 edge of str 16, bin 16, array 16 and map 16 is not here: a body of
/// 65535 items is more than 100 KB of hex per case.
/// </summary>
internal static class HeaderBoundaryCases
{
    public static void Add(Builder b, List<Case> cases)
    {
        var rules = R("OT-WIRE-011");
        var text = (int n) => string.Concat(Enumerable.Repeat("61", n));
        (string Name, string Header, int Length)[] strings =
        [
            ("str8-header-holding-0-bytes", "d900", 0),
            ("str8-header-holding-31-bytes", "d91f", 31),
            ("str16-header-holding-32-bytes", "da0020", 32),
            ("str16-header-holding-255-bytes", "da00ff", 255),
            ("str32-header-holding-256-bytes", "db00000100", 256),
        ];
        foreach (var (name, header, length) in strings)
        {
            cases.Add(
                b.RefuseMp(
                    "string",
                    "non-shortest-" + name,
                    header + text(length),
                    "non-shortest",
                    rules
                )
            );
        }

        (string Name, string Header, int Length)[] blobs =
        [
            ("bin16-header-holding-0-bytes", "c50000", 0),
            ("bin16-header-holding-255-bytes", "c500ff", 255),
            ("bin32-header-holding-256-bytes", "c600000100", 256),
        ];
        foreach (var (name, header, length) in blobs)
        {
            cases.Add(
                b.RefuseMp(
                    "bytes",
                    "non-shortest-" + name,
                    header + text(length),
                    "non-shortest",
                    rules
                )
            );
        }

        (string Name, string Header, int Length)[] lists =
        [
            ("array16-header-holding-0-items", "dc0000", 0),
            ("array16-header-holding-15-items", "dc000f", 15),
            ("array32-header-holding-16-items", "dd00000010", 16),
        ];
        foreach (var (name, header, length) in lists)
        {
            cases.Add(
                b.RefuseMp(
                    "list",
                    "non-shortest-" + name,
                    header + string.Concat(Enumerable.Repeat("00", length)),
                    "non-shortest",
                    rules,
                    slot: "list<int32>"
                )
            );
        }

        (string Name, string Header, int Length)[] maps =
        [
            ("map16-header-holding-0-entries", "de0000", 0),
            ("map16-header-holding-15-entries", "de000f", 15),
            ("map32-header-holding-16-entries", "df00000010", 16),
        ];
        foreach (var (name, header, length) in maps)
        {
            // one-letter keys a, b, ... in byte order, each with the value 0
            var entries = string.Concat(
                Enumerable
                    .Range(0, length)
                    .Select(i => "a1" + Hex.Encode([(byte)(0x61 + i)]) + "00")
            );
            cases.Add(
                b.RefuseMp(
                    "map",
                    "non-shortest-" + name,
                    header + entries,
                    "non-shortest",
                    rules,
                    slot: "map<int32>"
                )
            );
        }
    }
}
