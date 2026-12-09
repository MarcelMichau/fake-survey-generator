using System.Collections.Concurrent;
using Microsoft.Playwright;
using TUnit.Playwright;

namespace FakeSurveyGenerator.Acceptance.Tests;

[NotInParallel("browser")]
public class EndToEndTests : ContextTest
{
    [ClassDataSource<AcceptanceTestFixture>(Shared = SharedType.PerTestSession)]
    public required AcceptanceTestFixture TestFixture { get; init; }
    private HttpClient UiClient => TestFixture.App!.CreateHttpClient("ui", "https");

    public override BrowserNewContextOptions ContextOptions(TestContext testContext)
    {
        return new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true
        };
    }

    [Test]
    public async Task GivenRunningApp_WhenOpeningUiWithPlaywright_ThenIndexPageIsDisplayed(CancellationToken cancellationToken)
    {
        Console.WriteLine("Running Playwright UI Index Page Test...");

        var url = $"{UiClient.BaseAddress}";

        Console.WriteLine($"Navigating to {url}");

        await UiTestDiagnostics.RunAsync(Context, async page =>
        {
            await GotoUntilRenderedAsync(page, url);

            var title = await page.TextContentAsync("h1");
            await Assert.That(title).IsEqualTo("Fake Survey Generator");
        });
    }

    private static async Task GotoUntilRenderedAsync(IPage page, string url, int maxAttempts = 3)
    {
        const string networkChanged = "ERR_NETWORK_CHANGED";
        var failedUrls = new ConcurrentQueue<string>();
        page.RequestFailed += (_, request) =>
        {
            if (request.Failure?.Contains(networkChanged) == true) failedUrls.Enqueue(request.Url);
        };

        for (var attempt = 1; ; attempt++)
        {
            failedUrls.Clear();
            try
            {
                await page.GotoAsync(url);
                await page.Locator("h1").WaitForAsync();
                return;
            }
            catch (PlaywrightException exception) when (attempt < maxAttempts &&
                (!failedUrls.IsEmpty || exception.Message.Contains(networkChanged)))
            {
                var failed = failedUrls.IsEmpty ? url : string.Join(", ", failedUrls.Distinct());
                var message = $"UI load attempt {attempt} of {maxAttempts} hit {networkChanged}; reloading. Failed: {failed}";
                Console.WriteLine(message);
                await File.AppendAllTextAsync(
                    Path.Combine(TestContext.ResultsDirectory, "ui-load-retries.log"),
                    $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}");
            }
        }
    }
}
