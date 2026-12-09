using System.Net;
using System.Text.Json;

namespace FakeSurveyGenerator.Testing;

public static class HttpAssert
{
    public static async Task StatusAsync(HttpStatusCode expected, HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.StatusCode != expected)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Expected {(int)expected} {expected}, got {(int)response.StatusCode} {response.StatusCode}. Body: {body}");
        }
    }

    public static async Task<JsonElement> ProblemAsync(HttpStatusCode expected, string? code, HttpResponseMessage response)
    {
        await StatusAsync(expected, response);
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
        {
            throw new InvalidOperationException($"Expected application/problem+json, got {response.Content.Headers.ContentType?.MediaType}.");
        }

        var problem = JsonElement.Parse(await response.Content.ReadAsStringAsync());
        if (code is not null && (!problem.TryGetProperty("code", out var actual) || actual.GetString() != code))
        {
            throw new InvalidOperationException($"Expected problem code '{code}'. Body: {problem}");
        }

        if (!problem.TryGetProperty("traceId", out _))
        {
            throw new InvalidOperationException($"Every ProblemDetails carries a traceId. Body: {problem}");
        }

        return problem;
    }
}
