// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;

namespace VectorGen;

/// <summary>A reader or writer refusal; <see cref="Reason"/> is a code from the slot table.</summary>
internal sealed class Refusal : Exception
{
    public Refusal(string reason)
        : base(reason)
    {
        Reason = reason;
    }

    public Refusal()
        : this("refusal") { }

    public Refusal(string message, Exception innerException)
        : base(message, innerException)
    {
        Reason = message;
    }

    /// <summary>The reason code.</summary>
    public string Reason { get; }
}
