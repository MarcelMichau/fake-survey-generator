using Azure.Core;
using Microsoft.Extensions.Time.Testing;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;

namespace FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis;

[TestClass]
public sealed class SurveyAnalysisTokenProviderTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task FreshToken_IsReused()
    {
        var clock = new FakeTimeProvider();
        var credential = new CountingCredential(clock, TimeSpan.FromHours(1));
        using var provider = new AzureCredentialSurveyAnalysisTokenProvider(credential, clock);

        var first = await provider.GetTokenAsync(TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(54));
        var second = await provider.GetTokenAsync(TestContext.CancellationToken);

        Assert.AreEqual("token-1", first);
        Assert.AreEqual("token-1", second);
        Assert.AreEqual(1, credential.RequestCount);
        Assert.AreEqual("https://cognitiveservices.azure.com/.default", credential.LastScopes.Single());
    }

    [TestMethod]
    public async Task TokenNearExpiry_IsRefreshed()
    {
        var clock = new FakeTimeProvider();
        var credential = new CountingCredential(clock, TimeSpan.FromHours(1));
        using var provider = new AzureCredentialSurveyAnalysisTokenProvider(credential, clock);

        await provider.GetTokenAsync(TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(55));
        var refreshed = await provider.GetTokenAsync(TestContext.CancellationToken);

        Assert.AreEqual("token-2", refreshed);
        Assert.AreEqual(2, credential.RequestCount);
    }

    private sealed class CountingCredential(TimeProvider clock, TimeSpan lifetime) : TokenCredential
    {
        public int RequestCount { get; private set; }

        public string[] LastScopes { get; private set; } = [];

        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) => throw new NotSupportedException();

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            RequestCount++;
            LastScopes = requestContext.Scopes;
            return ValueTask.FromResult(new AccessToken($"token-{RequestCount}", clock.GetUtcNow() + lifetime));
        }
    }
}
