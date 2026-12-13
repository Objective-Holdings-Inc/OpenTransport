using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The line and column a finding gets: where the value at its pointer starts. The positions are pinned against a
/// full map of every pointer of the text (the way the locator first worked), so a faster locator cannot move one.
/// </summary>
internal sealed class JsonTextLocatorTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "spec", "catalog.md")))
            {
                return d.FullName;
            }
        }

        throw new InvalidOperationException("no spec/catalog.md above the test binary");
    }

    private static Finding At(string pointer) => new("schema", pointer, "m");

    private static (int? Line, int? Column) Position(string text, string pointer)
    {
        var located = JsonTextLocator.Locate(text, [At(pointer)]).Single();
        return (located.Line, located.Column);
    }

    private const string DOCUMENT =
        "{\n  \"name\": \"x\",\n  \"obj\": {\n    \"k\": [1, 2]\n  },\n  \"n\": 5\n}";

    [Test]
    [Arguments("", 1, 1)]
    [Arguments("/name", 2, 11)]
    [Arguments("/obj", 3, 10)]
    [Arguments("/obj/k", 4, 10)]
    [Arguments("/obj/k/0", 4, 11)]
    [Arguments("/obj/k/1", 4, 14)]
    [Arguments("/n", 6, 8)]
    public async Task APointerIsWhereItsValueStartsNotWhereItsNameStarts(
        string pointer,
        int line,
        int column
    )
    {
        await Assert.That(Position(DOCUMENT, pointer)).IsEqualTo(((int?)line, (int?)column));
    }

    [Test]
    public async Task AnElementAfterSkippedContainersOfAnArrayKeepsItsIndex()
    {
        // [1] and {"b":2} are skipped, no finding points into them; the index of the next element must still be 2
        await Assert
            .That(Position("{\"a\":[[1],{\"b\":2},3]}", "/a/2"))
            .IsEqualTo(((int?)1, (int?)19));
    }

    [Test]
    public async Task TheRootStartsAfterTheWhiteSpaceBeforeIt()
    {
        await Assert.That(Position("\n  {}", string.Empty)).IsEqualTo(((int?)2, (int?)3));
    }

    [Test]
    [Arguments("/missing")]
    [Arguments("/obj/k/2")]
    [Arguments("/name/deeper")]
    [Arguments("name")]
    [Arguments("/obj/k/01")]
    public async Task APointerThatNamesNoValueIsLeftWithoutAPosition(string pointer)
    {
        await Assert.That(Position(DOCUMENT, pointer)).IsEqualTo(((int?)null, (int?)null));
    }

    [Test]
    public async Task AnEscapedNameIsFoundByItsEscapedPointer()
    {
        const string text = "{\"a/b\": 1, \"c~d\": 2, \"\": 3}";

        await Assert.That(Position(text, "/a~1b")).IsEqualTo(((int?)1, (int?)9));
        await Assert.That(Position(text, "/c~0d")).IsEqualTo(((int?)1, (int?)19));
        await Assert.That(Position(text, "/")).IsEqualTo(((int?)1, (int?)26));
    }

    [Test]
    public async Task EveryFindingOfOneCallGetsItsOwnPosition()
    {
        var located = JsonTextLocator.Locate(
            DOCUMENT,
            [At("/n"), At("/missing"), At("/obj/k/1"), At("/n"), At("")]
        );

        await Assert
            .That(located.Select(f => (f.Line, f.Column)).ToArray())
            .IsEquivalentTo(new (int?, int?)[] { (6, 8), (null, null), (4, 14), (6, 8), (1, 1) });
    }

    public static IEnumerable<string> Documents()
    {
        yield return Path.Combine("conformance", "catalog", "rich.catalog.json");
        yield return Path.Combine("vectors", "ieee.json");
    }

    // The position of every pointer of the text, by the first algorithm: a map of every node, the last position
    // written for a pointer winning (a property name is overwritten by its value).
    private static Dictionary<string, (int Line, int Column)> FullMap(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var map = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 256 });
        var names = new List<string?>();
        var isArray = new List<bool>();
        var index = new List<int>();

        string PointerNow()
        {
            var pointer = new StringBuilder();
            for (var i = 0; i < names.Count; i++)
            {
                if (isArray[i])
                {
                    pointer.Append('/').Append(index[i]);
                }
                else if (names[i] is { } name)
                {
                    pointer.Append('/').Append(CatalogChecker.Escape(name));
                }
            }

            return pointer.ToString();
        }

        var lineStarts = new List<int> { 0 };
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n')
            {
                lineStarts.Add(i + 1);
            }
        }

        (int, int) Where(long offset)
        {
            var found = lineStarts.BinarySearch((int)offset);
            var line = found >= 0 ? found : ~found - 1;
            return (line + 1, (int)offset - lineStarts[line] + 1);
        }

        void Finish()
        {
            if (names.Count == 0)
            {
                return;
            }

            if (isArray[^1])
            {
                index[^1]++;
            }
            else
            {
                names[^1] = null;
            }
        }

        map[string.Empty] = Where(0);
        while (reader.Read())
        {
            var at = Where(reader.TokenStartIndex);
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    map[PointerNow()] = at;
                    names.Add(null);
                    isArray.Add(reader.TokenType == JsonTokenType.StartArray);
                    index.Add(0);
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    names.RemoveAt(names.Count - 1);
                    isArray.RemoveAt(isArray.Count - 1);
                    index.RemoveAt(index.Count - 1);
                    Finish();
                    break;
                case JsonTokenType.PropertyName:
                    names[^1] = reader.GetString();
                    map[PointerNow()] = at;
                    break;
                default:
                    map[PointerNow()] = at;
                    Finish();
                    break;
            }
        }

        return map;
    }

    [Test]
    [MethodDataSource(nameof(Documents))]
    public async Task EveryPointerOfADocumentGetsThePositionOfTheFullMap(string file)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Root, file)).ConfigureAwait(false);
        var expected = FullMap(text);
        var pointers = expected.Keys.Order(StringComparer.Ordinal).ToList();

        // every pointer at once, and a sparse subset: containers no finding points into are skipped then
        var wrong = new List<string>();
        List<string> everySeventh = [.. pointers.Where((_, i) => i % 7 == 0)];
        List<string> sparse = [.. pointers.Where((_, i) => i % 53 == 3)];
        foreach (var subset in new[] { pointers, everySeventh, sparse })
        {
            var located = JsonTextLocator.Locate(text, [.. subset.Select(At)]);
            for (var i = 0; i < subset.Count; i++)
            {
                var expectedAt = expected[subset[i]];
                if ((located[i].Line, located[i].Column) != (expectedAt.Line, expectedAt.Column))
                {
                    wrong.Add(
                        $"{subset[i]}: {located[i].Line}:{located[i].Column} instead of {expectedAt}"
                    );
                }
            }
        }

        await Assert.That(pointers.Count).IsGreaterThan(100);
        await Assert.That(string.Join("\n", wrong.Take(10))).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AFindingAtTheRootReadsNothingOfTheDocument()
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Root, "vectors", "ieee.json"))
            .ConfigureAwait(false);
        var findings = new[] { At(string.Empty) };
        _ = JsonTextLocator.Locate(text, findings);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var located = JsonTextLocator.Locate(text, findings);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(located[0].Line).IsEqualTo(1);
        await Assert.That(allocated).IsLessThan(4096);
    }

    [Test]
    public async Task AFindingBelowTheRootDoesNotMakeTheLocatorBuildAPointerForEachNode()
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Root, "vectors", "ieee.json"))
            .ConfigureAwait(false);
        var pointer = FullMap(text)
            .Keys.Order(StringComparer.Ordinal)
            .First(k => k.Count(c => c == '/') == 3);
        var findings = new[] { At(pointer) };
        _ = JsonTextLocator.Locate(text, findings);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var located = JsonTextLocator.Locate(text, findings);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(located[0].Line).IsNotNull();
        // the bytes of the text and the starts of its lines, not a pointer text for each of its nodes
        await Assert.That(allocated).IsLessThan(2L * Encoding.UTF8.GetByteCount(text));
    }
}
