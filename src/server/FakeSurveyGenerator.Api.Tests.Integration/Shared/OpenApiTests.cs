using FakeSurveyGenerator.Api.Tests.Integration.Setup;
using System.Text.Json;

namespace FakeSurveyGenerator.Api.Tests.Integration.Shared;

public sealed class OpenApiTests
{
    [ClassDataSource<IntegrationTestFixture>(Shared = SharedType.PerTestSession)]
    public required IntegrationTestFixture TestFixture { get; init; }

    private HttpClient Client => TestFixture.Factory!.CreateClient();

    [Test]
    public async Task GivenAnyUser_WhenMakingRequestToApiDocsRoute_ThenSuccessResponseShouldBeReturned()
    {
        var response = await Client.GetAsync("/api-docs");
        response.EnsureSuccessStatusCode();
    }

    [Test]
    public async Task GivenAnyUser_WhenMakingRequestToOpenApiJsonRoute_ThenOpenApi32DocumentShouldBeReturned()
    {
        var response = await Client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();

        var document = await response.Content.ReadFromJsonAsync<JsonDocument>();

        await Assert.That(document).IsNotNull();
        await Assert.That(document!.RootElement.GetProperty("openapi").GetString()).IsEqualTo("3.2.0");
    }

    [Test]
    [Arguments("/api-docs")]
    [Arguments("/api-docs/v1")]
    public async Task GivenAnyUser_WhenRequestingApiDocs_ThenOpenerPolicyShouldAllowTheSignInPopup(string path)
    {
        var response = await Client.GetAsync(path);
        response.EnsureSuccessStatusCode();

        await Assert.That(response.Headers.GetValues("Cross-Origin-Opener-Policy").Single()).IsEqualTo("unsafe-none");
    }

    [Test]
    [Arguments("/")]
    [Arguments("/openapi/v1.json")]
    public async Task GivenAnyUser_WhenRequestingOutsideApiDocs_ThenOpenerPolicyShouldBeSameOrigin(string path)
    {
        var response = await Client.GetAsync(path);
        response.EnsureSuccessStatusCode();

        await Assert.That(response.Headers.GetValues("Cross-Origin-Opener-Policy").Single()).IsEqualTo("same-origin");
    }
}