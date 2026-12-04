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
    private const long MaxUploadBytes = 16 * 1024 * 1024;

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
        using var stream = args.File.OpenReadStream(MaxUploadBytes);
        using var reader = new StreamReader(stream);
        _text = await reader.ReadToEndAsync();
        Validate();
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
            _text = await Http.GetStringAsync(new Uri(_url, UriKind.Absolute));
            Validate();
        }
        catch (Exception e)
            when (e is HttpRequestException or UriFormatException or TaskCanceledException)
        {
            _error = e.Message;
        }
    }

    private void Validate()
    {
        _error = null;
        _result = new SpecValidator().Validate(_text);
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
