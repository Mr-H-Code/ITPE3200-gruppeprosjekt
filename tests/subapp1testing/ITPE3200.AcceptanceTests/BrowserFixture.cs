using Microsoft.Playwright;

namespace ITPE3200.AcceptanceTests;

public sealed class BrowserFixture : IAsyncLifetime
{
    private IPlaywright? playwright;
    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        playwright = await Playwright.CreateAsync();
        try
        {
            Browser = await playwright.Chromium.LaunchAsync(new()
            {
                Headless = Environment.GetEnvironmentVariable("MVC_PLAYWRIGHT_HEADED") != "1"
            });
        }
        catch
        {
            playwright.Dispose();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (Browser is not null)
                await Browser.CloseAsync();
        }
        finally { playwright?.Dispose(); }
    }
}
