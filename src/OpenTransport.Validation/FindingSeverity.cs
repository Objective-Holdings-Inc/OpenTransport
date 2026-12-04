namespace OpenTransport.Validation;

/// <summary>How serious a <see cref="Finding"/> is.</summary>
public enum FindingSeverity
{
    /// <summary>The document is refused.</summary>
    Error = 0,

    /// <summary>The document is accepted and the finding is advice.</summary>
    Warning = 1,
}
