using Azure.Core;

namespace FakeSurveyGenerator.Application.Infrastructure.SurveyAnalysis;

internal interface ISurveyAnalysisTokenProvider
{
    ValueTask<string> GetTokenAsync(CancellationToken cancellationToken);
}

internal sealed class AzureCredentialSurveyAnalysisTokenProvider(TokenCredential credential, TimeProvider timeProvider)
    : ISurveyAnalysisTokenProvider, IDisposable
{
    internal const string Scope = "https://cognitiveservices.azure.com/.default";

    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private volatile CachedToken? _cachedToken;

    public async ValueTask<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (TryGetCachedToken() is { } token) return token;

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (TryGetCachedToken() is { } refreshedToken) return refreshedToken;

            var accessToken = await credential.GetTokenAsync(new TokenRequestContext([Scope]), cancellationToken);
            _cachedToken = new CachedToken(accessToken.Token, accessToken.ExpiresOn - RefreshMargin);
            return accessToken.Token;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void Dispose() => _refreshLock.Dispose();

    private string? TryGetCachedToken()
    {
        var cachedToken = _cachedToken;
        return cachedToken is not null && timeProvider.GetUtcNow() < cachedToken.RefreshAt ? cachedToken.Value : null;
    }

    private sealed record CachedToken(string Value, DateTimeOffset RefreshAt);
}
