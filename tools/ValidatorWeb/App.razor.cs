// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using OpenTransport.Validation;

namespace ValidatorWeb;

/// <summary>The static validator page: pick a file, paste JSON, or load a URL.</summary>
public sealed partial class App : IDisposable
{
    /// <summary>The one size cap of a document from the file input, a paste or a URL: 16 MiB.</summary>
    private const int MAX_DOCUMENT_BYTES = 16 * 1024 * 1024;

    private static readonly SpecValidator Validator = new(
        new ValidationOptions { MaxDocumentBytes = MAX_DOCUMENT_BYTES }
    );

    private string _url = "";
    private string? _error;
    private string? _downloadHref;
    private ValidationResult? _result;

    // the result of the bytes of a file or URL, while the box still shows what was loaded: the box holds a decoded
    // copy (bad bytes shown as U+FFFD), so Validate on an unedited box shows the result of the bytes, not of the copy
    private ValidationResult? _loaded;
    private DotNetObjectReference<App>? _self;

    [Inject]
    private HttpClient Http { get; set; } = default!;

    [Inject]
    private IJSRuntime Js { get; set; } = default!;

    /// <inheritdoc />
    public void Dispose() => _self?.Dispose();

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            _self = DotNetObjectReference.Create(this);
            try
            {
                await Js.InvokeVoidAsync("openTransportDocument.watch", "document", _self);
            }
            catch (JSException e)
            {
                Refuse(e.Message);
                StateHasChanged();
            }
        }
    }

    /// <summary>Called by the page when the text box changes: the result no longer describes what is in it.</summary>
    [JSInvokable]
    public void TextChanged()
    {
        _error = null;
        _result = null;
        _loaded = null;
        _downloadHref = null;
        StateHasChanged();
    }

    private async Task ValidateBox()
    {
        if (_loaded is not null)
        {
            Show(_loaded);
            return;
        }

        try
        {
            var units = await Js.InvokeAsync<byte[]>("openTransportDocument.read", "document");
            // the code units as they are, a lone surrogate included: the validator refuses it with a finding
            Show(Validator.Validate(new string(MemoryMarshal.Cast<byte, char>(units.AsSpan()))));
        }
        catch (JSException e)
        {
            Refuse(e.Message);
        }
    }

    private async Task LoadFile(InputFileChangeEventArgs args)
    {
        _error = null;
        if (args.File.Size > MAX_DOCUMENT_BYTES)
        {
            Refuse(TooLarge());
            return;
        }

        using var stream = args.File.OpenReadStream(MAX_DOCUMENT_BYTES);
        await ReadCappedAsync(stream);
    }

    private async Task LoadUrl()
    {
        _error = null;
        if (string.IsNullOrWhiteSpace(_url))
        {
            Refuse("enter a URL");
            return;
        }

        try
        {
            using var response = await Http.GetAsync(
                new Uri(_url, UriKind.Absolute),
                HttpCompletionOption.ResponseHeadersRead
            );
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MAX_DOCUMENT_BYTES)
            {
                Refuse(TooLarge());
                return;
            }

            using var stream = await response.Content.ReadAsStreamAsync();
            await ReadCappedAsync(stream);
        }
        catch (Exception e)
            when (e is HttpRequestException or UriFormatException or TaskCanceledException)
        {
            Refuse(e.Message);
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
                        (int)Math.Min(chunk.Length, MAX_DOCUMENT_BYTES + 1L - buffer.Length)
                    )
                )
            ) > 0
        )
        {
            await buffer.WriteAsync(chunk.AsMemory(0, read));
            if (buffer.Length > MAX_DOCUMENT_BYTES)
            {
                Refuse(TooLarge());
                return;
            }
        }

        // the bytes are validated as they are: a reader that decoded them would replace bad UTF-8 or honour a byte order mark
        var (result, shown) = Judge(buffer);
        try
        {
            await Js.InvokeVoidAsync("openTransportDocument.write", "document", shown);
            _loaded = result;
            Show(result);
        }
        catch (JSException e)
        {
            Refuse(e.Message);
        }
    }

    private static (ValidationResult Result, string Shown) Judge(MemoryStream buffer)
    {
        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        return (Validator.Validate(bytes), Encoding.UTF8.GetString(bytes));
    }

    /// <summary>Shows the error and drops the previous result, so "Valid." never sits beside a refusal.</summary>
    private void Refuse(string message)
    {
        _error = message;
        _result = null;
        _loaded = null;
        _downloadHref = null;
    }

    private static string TooLarge() =>
        "the document is larger than the limit of "
        + MAX_DOCUMENT_BYTES.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + " bytes";

    private void Show(ValidationResult result)
    {
        _error = null;
        _result = result;
        var payload = JsonSerializer.Serialize(
            result.Findings.Select(static f => new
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
