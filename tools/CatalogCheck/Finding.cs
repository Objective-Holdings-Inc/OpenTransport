namespace CatalogCheck;

/// <summary>
/// One fault of a catalog: the closed code of <c>spec/catalog.md</c> section 12, the JSON pointer of the
/// element it concerns, and a message. Other implementations match the code and the path; the message is the
/// text of this tool.
/// </summary>
/// <param name="Code">The code, for example <c>invalid-position</c>.</param>
/// <param name="Path">The JSON pointer of the faulty element, for example <c>/types/3/members/0</c>.</param>
/// <param name="Message">What is wrong, naming the elements.</param>
internal sealed record Finding(string Code, string Path, string Message)
{
    /// <summary>The line the tool prints: path, code, message.</summary>
    public override string ToString() => $"{Path}: {Code}: {Message}";
}
