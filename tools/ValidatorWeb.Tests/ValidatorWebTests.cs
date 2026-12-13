// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Playwright;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace ValidatorWeb.Tests;

internal sealed class ValidatorWebTests
{
    private static readonly string Site = Path.Combine(AppContext.BaseDirectory, "site", "wwwroot");

    [Test]
    public async Task AGoodCatalogShowsValidAndABadCatalogShowsFindings()
    {
        if (!Directory.Exists(Site))
        {
            throw new DirectoryNotFoundException(
                "ValidatorWeb publish output was not found at "
                    + Site
                    + "; the test project publishes it after Build"
            );
        }

        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await playwright
            .Chromium.LaunchAsync(
                new BrowserTypeLaunchOptions { Channel = "chrome", Headless = true }
            )
            .ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await browser.NewPageAsync().ConfigureAwait(false);
        page.SetDefaultTimeout(120_000);
        var console = new List<string>();
        page.Console += (_, msg) => console.Add(msg.Type + ": " + msg.Text);
        page.PageError += (_, err) => console.Add("pageerror: " + err);
        await page.GotoAsync(
                site.Origin + "/",
                new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }
            )
            .ConfigureAwait(false);
        try
        {
            await page.WaitForSelectorAsync("#validate").ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException(
                "Blazor did not render #validate. page="
                    + await page.ContentAsync().ConfigureAwait(false)
                    + " console="
                    + string.Join(" | ", console)
            );
        }

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/good.catalog.json")
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='true']").ConfigureAwait(false);
        var goodKind = await page.Locator("#status")
            .GetAttributeAsync("data-kind")
            .ConfigureAwait(false);
        await Assert.That(goodKind).IsEqualTo("Catalog");

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/bad.catalog.json")
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='false']").ConfigureAwait(false);
        var count = await page.Locator("#status")
            .GetAttributeAsync("data-count")
            .ConfigureAwait(false);
        await Assert.That(int.Parse(count!, CultureInfo.InvariantCulture)).IsGreaterThan(0);
        await Assert
            .That(
                await page.Locator(".finding[data-code='negative-order']")
                    .CountAsync()
                    .ConfigureAwait(false)
            )
            .IsGreaterThan(0);
        await Assert
            .That(await page.Locator("#download").IsVisibleAsync().ConfigureAwait(false))
            .IsTrue();
    }

    [Test]
    public async Task AnOversizeDocumentIsRefusedFromPasteAndFromUrl()
    {
        var oversize = await OversizeSample.CreateAsync(Site).ConfigureAwait(false);
        await using var oversizeScope = oversize.ConfigureAwait(false);
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/" + oversize.Name)
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#error").ConfigureAwait(false);
        await Assert
            .That(await page.Locator("#error").InnerTextAsync().ConfigureAwait(false))
            .Contains(OversizeSample.CAP.ToString(CultureInfo.InvariantCulture));

        await page.Locator("#document")
            .EvaluateAsync(
                "(el, n) => { el.value = 'a'.repeat(n + 1); el.dispatchEvent(new Event('input', { bubbles: true })); }",
                OversizeSample.CAP
            )
            .ConfigureAwait(false);
        await page.Locator("#validate").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='false']").ConfigureAwait(false);
        await Assert
            .That(
                await page.Locator(".finding[data-code='schema']")
                    .InnerTextAsync()
                    .ConfigureAwait(false)
            )
            .Contains("the limit is " + OversizeSample.CAP.ToString(CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task AnOversizeUrlWithNoContentLengthIsRefusedByTheBoundedRead()
    {
        var oversize = await OversizeSample.CreateAsync(Site).ConfigureAwait(false);
        await using var oversizeScope = oversize.ConfigureAwait(false);
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);
        IResponse? chunked = null;
        page.Response += (_, response) =>
        {
            if (
                response.Url.EndsWith("/chunked/samples/" + oversize.Name, StringComparison.Ordinal)
            )
            {
                chunked = response;
            }
        };

        await page.Locator("#url")
            .FillAsync(site.Origin + "/chunked/samples/" + oversize.Name)
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#error").ConfigureAwait(false);

        await Assert
            .That(await page.Locator("#error").InnerTextAsync().ConfigureAwait(false))
            .Contains(OversizeSample.CAP.ToString(CultureInfo.InvariantCulture));
        await Assert.That(chunked).IsNotNull();
        var headers = await chunked!.AllHeadersAsync().ConfigureAwait(false);
        await Assert.That(headers.ContainsKey("content-length")).IsFalse();
        await Assert.That(headers["transfer-encoding"]).IsEqualTo("chunked");
    }

    [Test]
    public async Task ASizeRefusalFromUrlOrFileClearsThePreviousValidResult()
    {
        var oversize = await OversizeSample.CreateAsync(Site).ConfigureAwait(false);
        await using var oversizeScope = oversize.ConfigureAwait(false);
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/good.catalog.json")
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='true']").ConfigureAwait(false);

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/" + oversize.Name)
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#error").ConfigureAwait(false);
        await Assert
            .That(await page.Locator("#status").CountAsync().ConfigureAwait(false))
            .IsEqualTo(0);
        await Assert
            .That(await page.Locator("#download").CountAsync().ConfigureAwait(false))
            .IsEqualTo(0);

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/good.catalog.json")
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='true']").ConfigureAwait(false);

        await page.Locator("#file")
            .SetInputFilesAsync(
                new FilePayload
                {
                    Name = "big.json",
                    MimeType = "application/json",
                    Buffer = new byte[OversizeSample.CAP + 1],
                }
            )
            .ConfigureAwait(false);
        await page.WaitForSelectorAsync("#error").ConfigureAwait(false);
        await Assert
            .That(await page.Locator("#status").CountAsync().ConfigureAwait(false))
            .IsEqualTo(0);
        await Assert
            .That(await page.Locator("#download").CountAsync().ConfigureAwait(false))
            .IsEqualTo(0);
    }

    [Test]
    public async Task AnEmptyUrlRefusalClearsThePreviousValidResult()
    {
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/good.catalog.json")
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='true']").ConfigureAwait(false);

        await page.Locator("#url").FillAsync(string.Empty).ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#error").ConfigureAwait(false);

        await Assert
            .That(await page.Locator("#error").InnerTextAsync().ConfigureAwait(false))
            .IsEqualTo("enter a URL");
        await Assert
            .That(await page.Locator("#status").CountAsync().ConfigureAwait(false))
            .IsEqualTo(0);
        await Assert
            .That(await page.Locator("#download").CountAsync().ConfigureAwait(false))
            .IsEqualTo(0);
    }

    [Test]
    public async Task ALoneSurrogateInTheTextBoxIsAFindingAndTheOldResultIsNotLeftBesideIt()
    {
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);
        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/good.catalog.json")
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='true']").ConfigureAwait(false);

        // an assignment keeps the lone surrogate; the input event tells the page the text changed
        await page.Locator("#document")
            .EvaluateAsync(
                "el => { el.value = '{\"a\":\"' + String.fromCharCode(0xD800) + '\"}'; el.dispatchEvent(new Event('input', { bubbles: true })); }"
            )
            .ConfigureAwait(false);
        await page.WaitForSelectorAsync(
                "#status",
                new PageWaitForSelectorOptions { State = WaitForSelectorState.Detached }
            )
            .ConfigureAwait(false);
        await page.Locator("#validate").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='false']").ConfigureAwait(false);

        await Assert
            .That(
                await page.Locator(".finding[data-code='schema']")
                    .InnerTextAsync()
                    .ConfigureAwait(false)
            )
            .Contains("unpaired surrogate");
    }

    [Test]
    public async Task AUrlThatServesBytesThatAreNotUtf8IsAFindingNotAReplacedText()
    {
        var bad = await OversizeSample
            .CreateBytesAsync(Site, [.. "{\"a\":\""u8, 0xED, 0xA0, 0x80, .. "\"}"u8])
            .ConfigureAwait(false);
        await using var badScope = bad.ConfigureAwait(false);
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);

        await page.Locator("#url")
            .FillAsync(site.Origin + "/samples/" + bad.Name)
            .ConfigureAwait(false);
        await page.Locator("#load-url").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='false']").ConfigureAwait(false);

        await Assert
            .That(
                await page.Locator(".finding[data-code='schema']")
                    .CountAsync()
                    .ConfigureAwait(false)
            )
            .IsEqualTo(1);

        // the box now holds a decoded copy (the bad bytes shown as U+FFFD); Validate must still judge the bytes
        await page.Locator("#validate").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='false']").ConfigureAwait(false);
        await Assert
            .That(
                await page.Locator(".finding[data-code='schema']")
                    .CountAsync()
                    .ConfigureAwait(false)
            )
            .IsEqualTo(1);
    }

    [Test]
    [Arguments(64)]
    [Arguments(65)]
    [Arguments(255)]
    [Arguments(256)]
    public async Task ACatalogNestedWithinTheDepthLimitIsAFindingNotAFaultOfTheHost(int depth)
    {
        var site = await StaticSite.StartAsync(Site).ConfigureAwait(false);
        await using var siteScope = site.ConfigureAwait(false);
        using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await LaunchAsync(playwright).ConfigureAwait(false);
        await using var browserScope = browser.ConfigureAwait(false);
        var page = await OpenValidatorAsync(browser, site).ConfigureAwait(false);
        var faults = new List<string>();
        page.PageError += (_, error) => faults.Add(error);

        // the catalog has an unknown key whose value is `depth` levels deep, past the 64 of the schema engine's reader
        await page.Locator("#document")
            .EvaluateAsync(
                "(el, n) => { el.value = '{\"format\":\"1.0\",\"extra\":' + '{\"x\":'.repeat(n - 1) + '1' + '}'.repeat(n - 1) + '}'; el.dispatchEvent(new Event('input', { bubbles: true })); }",
                depth
            )
            .ConfigureAwait(false);
        await page.Locator("#validate").ClickAsync().ConfigureAwait(false);
        await page.WaitForSelectorAsync("#status[data-valid='false']").ConfigureAwait(false);

        // the finding is the one the content deserves (the unknown key), not a refusal of the depth
        await Assert
            .That(
                await page.Locator(".finding[data-path='/extra']")
                    .InnerTextAsync()
                    .ConfigureAwait(false)
            )
            .Contains("OT-CAT-001");
        await Assert
            .That(await page.Locator(".finding").AllInnerTextsAsync().ConfigureAwait(false))
            .DoesNotContain(text =>
                text.Contains("maximum configured depth", StringComparison.Ordinal)
            );
        await Assert.That(string.Join(" | ", faults)).IsEqualTo(string.Empty);
    }

    private static Task<IBrowser> LaunchAsync(IPlaywright playwright) =>
        playwright.Chromium.LaunchAsync(
            new BrowserTypeLaunchOptions { Channel = "chrome", Headless = true }
        );

    private static async Task<IPage> OpenValidatorAsync(IBrowser browser, StaticSite site)
    {
        var page = await browser.NewPageAsync().ConfigureAwait(false);
        page.SetDefaultTimeout(120_000);
        await page.GotoAsync(
                site.Origin + "/",
                new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }
            )
            .ConfigureAwait(false);
        await page.WaitForSelectorAsync("#validate").ConfigureAwait(false);
        return page;
    }

    /// <summary>A published sample one byte over the 16 MiB cap, removed again on dispose.</summary>
    private sealed class OversizeSample : IAsyncDisposable
    {
        public const int CAP = 16 * 1024 * 1024;

        private readonly string _path;

        private OversizeSample(string name, string path)
        {
            Name = name;
            _path = path;
        }

        /// <summary>The file name under <c>samples/</c>; unique, because the tests run in parallel.</summary>
        public string Name { get; }

        public static async Task<OversizeSample> CreateBytesAsync(string site, byte[] content)
        {
            var name = "bytes-" + Guid.NewGuid().ToString("N") + ".json";
            var path = Path.Combine(site, "samples", name);
            await File.WriteAllBytesAsync(path, content).ConfigureAwait(false);
            return new OversizeSample(name, path);
        }

        public static async Task<OversizeSample> CreateAsync(string site)
        {
            var name = "oversize-" + Guid.NewGuid().ToString("N") + ".json";
            var path = Path.Combine(site, "samples", name);
            await File.WriteAllTextAsync(path, "{\"pad\":\"" + new string('a', CAP) + "\"}")
                .ConfigureAwait(false);
            return new OversizeSample(name, path);
        }

        public ValueTask DisposeAsync()
        {
            File.Delete(_path);
            return ValueTask.CompletedTask;
        }
    }
}
