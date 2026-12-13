using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace OpenTransport.Validation.Tests;

/// <summary>
/// The size of a document is counted without the UTF-8 encoder, which throws for a text over what an array holds, and a
/// stream is read no further than the limit, so no input makes a validator throw for its size.
/// </summary>
internal sealed class DocumentGateLimitTests
{
    [Test]
    [Arguments("")]
    [Arguments("a")]
    [Arguments("é")]
    [Arguments("€")]
    [Arguments("😀")]
    [Arguments("a€😀é")]
    public async Task TheLengthCountedByTheGateIsTheLengthOfTheEncoder(string text)
    {
        await Assert
            .That(DocumentGate.Utf8Length(text))
            .IsEqualTo(Encoding.UTF8.GetByteCount(text));
    }

    [Test]
    public async Task AnUnpairedSurrogateCountsAsTheEncoderCountsIt()
    {
        var text = new string(['a', '\ud800', 'b', '\udc00']);

        await Assert
            .That(DocumentGate.Utf8Length(text))
            .IsEqualTo(Encoding.UTF8.GetByteCount(text));
    }

    [Test]
    public async Task ATextOverTheMostBytesIsRefusedWithAMessageNotAnException()
    {
        var refused = DocumentGate.Check("{\"a\":\"é\"}", 256, DocumentGateMode.Strict, 9);
        var accepted = DocumentGate.Check("{\"a\":\"é\"}", 256, DocumentGateMode.Strict, 10);

        await Assert.That(refused).IsEqualTo("the document is 10 bytes of UTF-8 and the most is 9");
        await Assert.That(accepted).IsNull();
    }

    [Test]
    [Arguments(10, 10, true)]
    [Arguments(10, 9, false)]
    [Arguments(0, 5, true)]
    [Arguments(200_000, 200_000, true)]
    [Arguments(200_001, 200_000, false)]
    public async Task AStreamIsReadAtMostOneByteBeyondTheLimit(int length, int limit, bool read)
    {
        using var stream = new MemoryStream(new byte[length]);

        var bytes = DocumentGate.ReadAtMost(stream, limit);

        await Assert.That(bytes is not null).IsEqualTo(read);
        if (!read)
        {
            await Assert.That(stream.Position).IsEqualTo(limit + 1L);
        }
    }

    [Test]
    public async Task AValidatorRefusesAStreamOverTheLimitOfTheOptionsWithAFinding()
    {
        var validator = new SpecValidator(new ValidationOptions { MaxDocumentBytes = 20 });
        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes("{\"format\":\"1.0\",\"x\":[1,2,3,4,5,6]}")
        );

        var result = validator.Validate(stream);

        await Assert.That(result.Findings.Count).IsEqualTo(1);
        await Assert.That(result.Findings[0].Message).Contains("more than 20 bytes");
    }

    [Test]
    public async Task ACatalogCheckerRefusesAStreamOverTheLimitOfTheOptionsWithAFinding()
    {
        var checker = new CatalogChecker(new ValidationOptions { MaxDocumentBytes = 20 });
        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes("{\"format\":\"1.0\",\"x\":[1,2,3,4,5,6]}")
        );

        var findings = checker.Check(stream);

        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings.Single().Message).Contains("more than 20 bytes");
    }

    // bytes that decode to more characters than a string holds, and bytes more than the encoder takes, are a finding
    [Test]
    public async Task ADocumentOfBytesOverTheMostIsRefusedWithAMessageNotAnException()
    {
        var refused = DocumentGate.Check("{\"a\":1}"u8, 256, DocumentGateMode.Strict, 6);
        var accepted = DocumentGate.Check("{\"a\":1}"u8, 256, DocumentGateMode.Strict, 7);

        await Assert.That(refused).IsEqualTo("the document is 7 bytes of UTF-8 and the most is 6");
        await Assert.That(accepted).IsNull();
    }

    // a limit of the caller past what a text holds is read as what a text holds: a stream is read into an array, which cannot be larger
    [Test]
    [Arguments(0, DocumentGate.MAX_BYTES)]
    [Arguments(1, 1)]
    [Arguments(DocumentGate.MAX_BYTES, DocumentGate.MAX_BYTES)]
    [Arguments(int.MaxValue, DocumentGate.MAX_BYTES)]
    public async Task TheLimitOfAStreamIsNeverMoreThanATextHolds(int asked, int read)
    {
        await Assert.That(DocumentGate.ReadLimit(asked)).IsEqualTo(read);
    }
}
