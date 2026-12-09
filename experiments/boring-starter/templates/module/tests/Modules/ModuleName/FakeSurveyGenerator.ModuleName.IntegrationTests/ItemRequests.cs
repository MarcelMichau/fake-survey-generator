using System.Net.Http.Json;
using FakeSurveyGenerator.Modularity.Idempotency;

namespace FakeSurveyGenerator.ModuleName.IntegrationTests;

internal static class ItemRequests
{
    public static async Task<HttpResponseMessage> CreateItemAsync(this HttpClient client, string name, CancellationToken ct, string? idempotencyKey = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/modulename/items") { Content = JsonContent.Create(new { name }) };
        request.Headers.Add(IdempotencyEndpoints.HeaderName, idempotencyKey ?? Guid.NewGuid().ToString());
        return await client.SendAsync(request, ct);
    }
}

internal sealed record ItemDto(Guid Id, string Name, DateTimeOffset CreatedAt);
