using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace VectorGen.Tests;

internal sealed class MessageValueVectorTests
{
    private static readonly string Root =
        Generator.FindRoot(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("no spec/slots.json above the test binary");

    [Test]
    public async Task EveryCaseOfTheFileIsCountedAsItStates()
    {
        var file = JsonNode
            .Parse(
                await File.ReadAllTextAsync(Path.Combine(Root, "conformance", "session", "message-values.json"))
                    .ConfigureAwait(false)
            )!
            .AsObject();
        List<string> problems = [];
        foreach (var c in file["cases"]!.AsArray().Select(c => c!.AsObject()))
        {
            var id = (string)c["id"]!;
            var payload = c["hex"] is not null
                ? Hex.Decode((string)c["hex"]!)
                : Encoding.UTF8.GetBytes((string)c["text"]!);
            var counted =
                (string)c["codec"]! == "msgpack"
                    ? MessageValues.CountMessagePack(payload)
                    : MessageValues.CountJson(payload);
            if (counted != (long)c["values"]!)
            {
                problems.Add(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{id}: the walk counts {counted}, the file says {(long)c["values"]!}"
                    )
                );
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TheCaseIdsAreUniqueAndTheFileIsNotEmpty()
    {
        var file = JsonNode
            .Parse(
                await File.ReadAllTextAsync(Path.Combine(Root, "conformance", "session", "message-values.json"))
                    .ConfigureAwait(false)
            )!
            .AsObject();
        var ids = file["cases"]!.AsArray().Select(c => (string)c!["id"]!).ToList();
        await Assert.That(ids.Count).IsGreaterThan(20);
        await Assert.That(ids.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(ids.Count);
    }
}
