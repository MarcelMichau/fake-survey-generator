using System.Net;
using System.Text.RegularExpressions;

static class Tenant
{
    public static async Task<Guid> ForSubscriptionAsync(Guid subscription, CancellationToken cancellationToken)
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync($"https://management.azure.com/subscriptions/{subscription}?api-version=2022-12-01", cancellationToken);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        var match = Regex.Match(challenge, @"authorization_uri=""https://[^/]+/(?<tenant>[0-9a-fA-F-]{36})""");
        return response.StatusCode == HttpStatusCode.Unauthorized && match.Success
            ? Guid.Parse(match.Groups["tenant"].Value)
            : throw new InvalidOperationException($"Couldn't resolve the tenant of subscription {subscription}; pass --tenant.");
    }
}
