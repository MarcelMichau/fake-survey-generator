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
            await page.GotoAsync(url);
            await page.Locator("h1").WaitForAsync();

            var title = await page.TextContentAsync("h1");
            await Assert.That(title).IsEqualTo("Fake Survey Generator");
        });
    }
}