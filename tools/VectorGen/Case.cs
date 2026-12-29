// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System.Collections.Generic;

namespace VectorGen;

/// <summary>One vector case, in the order its fields are written.</summary>
internal sealed class Case
{
    public required string Id { get; init; }

    public required string Kind { get; init; }

    /// <summary>The full type expression of the slot, when it is not just the kind.</summary>
    public string? Slot { get; init; }

    public required string Expect { get; init; }

    public required IReadOnlyList<string> Rules { get; init; }

    public IReadOnlyList<string> Groups { get; init; } = [];

    /// <summary>decided (an owner ruling in the design lock); the schema still allows pending-owner but no vector carries it; null for a case that needs no marker.</summary>
    public string? Status { get; init; }

    public string? OpenPoint { get; init; }

    public V? Value { get; init; }

    public V? FoldedValue { get; init; }

    public string? MsgPack { get; init; }

    public string? Json { get; init; }

    public string? Wire { get; init; }

    public string? Input { get; init; }

    /// <summary>For a JSON refusal whose input is not text: the UTF-8 bytes in hex.</summary>
    public string? InputHex { get; init; }

    public string? Reason { get; init; }

    public Arithmetic? Arith { get; init; }

    /// <summary>The oracles that confirmed the case; the first is always "dotnet".</summary>
    public List<string> CheckedAgainst { get; } = ["dotnet"];

    /// <summary>The type expression the case is read and written with.</summary>
    public TypeRef Type => TypeRef.Parse(Slot ?? Kind);
}

/// <summary>An exact conversion or arithmetic case of decimal-arith.json.</summary>
internal sealed class Arithmetic
{
    public required string Op { get; init; }

    public required IReadOnlyList<V> Operands { get; init; }

    public string? Mode { get; init; }

    public string? From { get; init; }

    public string? To { get; init; }

    public V? Result { get; init; }
}
