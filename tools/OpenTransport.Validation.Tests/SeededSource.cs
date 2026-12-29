// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenTransport.Validation.Tests;

/// <summary>
/// A deterministic source of small numbers (splitmix64): the same seed gives the same sequence on every machine, so
/// a fuzz failure is reproduced by the index of its document. It is not random and is used for nothing else.
/// </summary>
internal sealed class SeededSource(ulong seed)
{
    private ulong _state = seed;

    /// <summary>A number in <c>[0, bound)</c>.</summary>
    public int Next(int bound)
    {
        _state += 0x9E3779B97F4A7C15UL;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (int)(z % (ulong)bound);
    }
}
