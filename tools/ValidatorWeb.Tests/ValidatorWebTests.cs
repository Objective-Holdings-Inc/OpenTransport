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

        await using var site = StaticSite.Start(Site);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(
            new BrowserTypeLaunchOptions { Channel = "chrome", Headless = true }
        );
        var page = await browser.NewPageAsync();
        page.SetDefaultTimeout(120_000);
        var console = new List<string>();
        page.Console += (_, msg) => console.Add(msg.Type + ": " + msg.Text);
        page.PageError += (_, err) => console.Add("pageerror: " + err);
        await page.GotoAsync(
            site.Origin + "/",
            new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }
        );
        try
        {
            await page.WaitForSelectorAsync("#validate");
        }
        catch (TimeoutException)
        {
            throw new TimeoutException(
                "Blazor did not render #validate. page="
                    + await page.ContentAsync()
                    + " console="
                    + string.Join(" | ", console)
            );
        }

        await page.Locator("#url").FillAsync(site.Origin + "/samples/good.catalog.json");
        await page.Locator("#load-url").ClickAsync();
        await page.WaitForSelectorAsync("#status[data-valid='true']");
        var goodKind = await page.Locator("#status").GetAttributeAsync("data-kind");
        await Assert.That(goodKind).IsEqualTo("Catalog");

        await page.Locator("#url").FillAsync(site.Origin + "/samples/bad.catalog.json");
        await page.Locator("#load-url").ClickAsync();
        await page.WaitForSelectorAsync("#status[data-valid='false']");
        var count = await page.Locator("#status").GetAttributeAsync("data-count");
        await Assert.That(int.Parse(count!, CultureInfo.InvariantCulture)).IsGreaterThan(0);
        await Assert
            .That(await page.Locator(".finding[data-code='negative-order']").CountAsync())
            .IsGreaterThan(0);
        await Assert.That(await page.Locator("#download").IsVisibleAsync()).IsTrue();
    }
}
