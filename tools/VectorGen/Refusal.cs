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
