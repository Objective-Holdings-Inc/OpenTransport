using System.Collections.Generic;
using System.Globalization;

namespace OpenTransport.Validation;

/// <summary>
/// How many findings, and how much pointer text, one validation lists (<see cref="ValidationOptions.MaxFindings"/>).
/// </summary>
/// <remarks>
/// A finding costs the length of its pointer, and a pointer is as long as the member names on its way, which a
/// document may make as long as itself. The budget is therefore a count of findings and a number of characters of
/// pointer: twice the length of the document (a pointer that escapes every character is that long) plus 64 Ki. Every check that lists findings takes room for one before it builds
/// its pointer and stops reading when there is none, so a document cannot make a list that is longer than itself by
/// more than the count allows. The checks run in a fixed order, so the findings kept are the first ones of that order.
/// </remarks>
internal sealed class FindingBudget
{
    private const long EXTRA_CHARACTERS = 64 * 1024;

    /// <summary>The most characters a string holds, and so the longest pointer a finding can have, whatever the options say.</summary>
    private const long MAX_POINTER = DocumentGate.MAX_BYTES;

    private readonly int _maxFindings;
    private readonly long _maxCharacters;
    private int _count;
    private long _characters;

    private FindingBudget(int maxFindings, long maxCharacters)
    {
        _maxFindings = maxFindings;
        _maxCharacters = maxCharacters;
    }

    /// <summary>True once a finding did not fit.</summary>
    public bool Exhausted { get; private set; }

    /// <summary>The budget of one validation of a document of <paramref name="documentLength"/> characters.</summary>
    public static FindingBudget For(ValidationOptions options, int documentLength) =>
        options.MaxFindings > 0
            ? new FindingBudget(options.MaxFindings, 2L * documentLength + EXTRA_CHARACTERS)
            : new FindingBudget(0, 0);

    /// <summary>Takes room for one finding whose pointer is <paramref name="pathLength"/> characters; false when there is none.</summary>
    /// <remarks>Once one finding did not fit, none does: the findings listed are the first ones, not the first ones that were short.</remarks>
    public bool TryTake(long pathLength)
    {
        if (pathLength > MAX_POINTER)
        {
            Exhausted = true;
            return false;
        }

        if (
            _maxFindings > 0
            && (Exhausted || _count >= _maxFindings || _characters + pathLength > _maxCharacters)
        )
        {
            Exhausted = true;
            return false;
        }

        _count++;
        _characters += pathLength;
        return true;
    }

    /// <summary>The findings that fit, in order.</summary>
    public List<Finding> Take(IEnumerable<Finding> findings)
    {
        var kept = new List<Finding>();
        foreach (var finding in findings)
        {
            if (!TryTake(finding.Path.Length))
            {
                break;
            }

            kept.Add(finding);
        }

        return kept;
    }

    /// <summary>The finding at the document that says the rest are not listed, or null when every finding fitted.</summary>
    public Finding? Summary() =>
        !Exhausted ? null
        : _maxFindings == 0
            ? new Finding(
                "schema",
                string.Empty,
                "a pointer of the document is longer than a string can hold: the finding at it is not listed"
            )
        : new Finding(
            "schema",
            string.Empty,
            $"the result lists at most {_maxFindings.ToString(CultureInfo.InvariantCulture)} findings and {_maxCharacters.ToString(CultureInfo.InvariantCulture)} characters of pointers: the rest are not listed (ValidationOptions.MaxFindings)"
        );
}
