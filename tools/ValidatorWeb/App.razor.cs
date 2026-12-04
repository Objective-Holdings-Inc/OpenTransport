using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using OpenTransport.Validation;

namespace ValidatorWeb;

/// <summary>The static validator page: pick a file, paste JSON, or load a URL.</summary>
public sealed partial class App
{
    /// <summary>The one size cap of a document from the file input, a paste or a URL: 16 MiB.</summary>
    private const int MaxDocumentBytes = 16 * 1024 * 1024;

    private static readonly SpecValidator Validator = new(
        new ValidationOptions { MaxDocumentBytes = MaxDocumentBytes }
    );

    private string _text = "";
    private string _url = "";
    private string? _error;
    private string? _downloadHref;
    private ValidationResult? _result;

    [Inject]
    private HttpClient Http { get; set; } = default!;

    private async Task LoadFile(InputFileChangeEventArgs args)
    {
        _error = null;
        if (args.File.Size > MaxDocumentBytes)
        {
            _error = TooLarge();
            return;
        }

        using var stream = args.File.OpenReadStream(MaxDocumentBytes);
        await ReadCappedAsync(stream);
    }

    private async Task LoadUrl()
    {
        _error = null;
        if (string.IsNullOrWhiteSpace(_url))
        {
            _error = "enter a URL";
            return;
        }

        try
        {
            using var response = await Http.GetAsync(
                new Uri(_url, UriKind.Absolute),
                HttpCompletionOption.ResponseHeadersRead
            );
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxDocumentBytes)
            {
                _error = TooLarge();
                return;
            }

            using var stream = await response.Content.ReadAsStreamAsync();
            await ReadCappedAsync(stream);
        }
        catch (Exception e)
            when (e is HttpRequestException or UriFormatException or TaskCanceledException)
        {
            _error = e.Message;
        }
    }

    private async Task ReadCappedAsync(Stream stream)
    {
        // never read more than one byte past the cap, whatever the source claims about its size
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;
        while (
            (
                read = await stream.ReadAsync(
                    chunk.AsMemory(
                        0,
                        (int)Math.Min(chunk.Length, MaxDocumentBytes + 1L - buffer.Length)
                    )
                )
            ) > 0
        )
        {
            await buffer.WriteAsync(chunk.AsMemory(0, read));
            if (buffer.Length > MaxDocumentBytes)
            {
                _error = TooLarge();
                return;
            }
        }

        buffer.Position = 0;
        using var reader = new StreamReader(buffer);
        _text = await reader.ReadToEndAsync();
        Validate();
    }

    private static string TooLarge() =>
        "the document is larger than the limit of "
        + MaxDocumentBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " bytes";

    private void Validate()
    {
        _error = null;
        _result = Validator.Validate(_text);
        var payload = JsonSerializer.Serialize(
            _result.Findings.Select(static f => new
            {
                f.Code,
                f.Path,
                f.Message,
                severity = f.Severity.ToString(),
                f.RuleId,
                f.Line,
                f.Column,
            })
        );
        _downloadHref = "data:application/json;charset=utf-8," + Uri.EscapeDataString(payload);
    }
}
