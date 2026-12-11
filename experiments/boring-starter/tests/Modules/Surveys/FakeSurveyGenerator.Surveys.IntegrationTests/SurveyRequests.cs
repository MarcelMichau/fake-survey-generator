using System.Security.Claims;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

internal sealed record UserDto(int Id, string DisplayName, string EmailAddress, string ExternalUserId, DateTimeOffset CreatedOn);

internal sealed record OptionDto(string OptionText, int NumberOfVotes, int PreferredNumberOfVotes);

internal sealed record SurveyDto(int Id, string Topic, string RespondentType, int NumberOfRespondents, bool IsRigged, DateTimeOffset CreatedOn, OptionDto[] Options);

internal sealed record UserSurveyDto(
    int Id, string Topic, string RespondentType, int NumberOfRespondents, int NumberOfOptions, string WinningOption, int WinningOptionNumberOfVotes,
    DateTimeOffset CreatedOn, string ETag);

internal sealed record NewOption(string OptionText, int PreferredNumberOfVotes = 0);

internal sealed record NewSurvey(string SurveyTopic, int NumberOfRespondents, string RespondentType, NewOption[] SurveyOptions)
{
    public static NewSurvey TabsOrSpaces(int respondents = 100) =>
        new($"Tabs or spaces? {Guid.NewGuid():N}", respondents, "Developers", [new("Tabs"), new("Spaces")]);
}

internal sealed class SurveyCaller(HttpClient client, string objectId) : IDisposable
{
    public static readonly string[] AllScopes = [SurveysPermissions.Read, SurveysPermissions.Write];

    public HttpClient Http { get; } = client;

    public string ObjectId { get; } = objectId;

    public static SurveyCaller New(ApiFactory api, string? name = "Synthetic User", string? email = "synthetic.user@example.test")
    {
        var caller = TestCaller.User(AllScopes) with
        {
            Claims = [.. name is null ? [] : new Claim[] { new("name", name) }, .. email is null ? [] : new Claim[] { new("email", email) }],
        };
        return new(api.CreateClient(caller), caller.ObjectId);
    }

    public static async Task<SurveyCaller> RegisteredAsync(ApiFactory api, CancellationToken ct)
    {
        var caller = New(api);
        using var response = await caller.RegisterAsync(ct);
        await HttpAssert.StatusAsync(System.Net.HttpStatusCode.Created, response);
        return caller;
    }

    public Task<HttpResponseMessage> RegisterAsync(CancellationToken ct) =>
        PostAsync("/v1/surveys/registration", null, null, ct);

    public Task<HttpResponseMessage> CreateAsync(object survey, CancellationToken ct) => CreateAsync(survey, null, ct);

    public Task<HttpResponseMessage> CreateAsync(object survey, string? idempotencyKey, CancellationToken ct) =>
        PostAsync("/v1/surveys", survey, idempotencyKey, ct);

    public Task<HttpResponseMessage> AnalyzeAsync(object survey, CancellationToken ct) => AnalyzeAsync(survey, null, ct);

    public Task<HttpResponseMessage> AnalyzeAsync(object survey, string? idempotencyKey, CancellationToken ct) =>
        PostAsync("/v1/surveys/analysis", survey, idempotencyKey, ct);

    public async Task<(SurveyDto Survey, string ETag)> CreatedAsync(NewSurvey survey, CancellationToken ct)
    {
        using var response = await CreateAsync(survey, ct);
        await HttpAssert.StatusAsync(System.Net.HttpStatusCode.Created, response);
        return ((await response.Content.ReadFromJsonAsync<SurveyDto>(ct))!, response.Headers.ETag!.ToString());
    }

    public Task<HttpResponseMessage> GetAsync(int id, CancellationToken ct) =>
        Http.GetAsync(new Uri($"/v1/surveys/{id}", UriKind.Relative), ct);

    public Task<HttpResponseMessage> ListAsync(CancellationToken ct) =>
        Http.GetAsync(new Uri("/v1/surveys", UriKind.Relative), ct);

    public async Task<UserSurveyDto[]> ListedAsync(CancellationToken ct)
    {
        using var response = await ListAsync(ct);
        await HttpAssert.StatusAsync(System.Net.HttpStatusCode.OK, response);
        return (await response.Content.ReadFromJsonAsync<UserSurveyDto[]>(ct))!;
    }

    public async Task<HttpResponseMessage> DeleteAsync(int id, string? ifMatch, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/v1/surveys/{id}");
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await Http.SendAsync(request, ct);
    }

    public void Dispose() => Http.Dispose();

    private async Task<HttpResponseMessage> PostAsync(string path, object? body, string? idempotencyKey, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        request.Headers.Add(IdempotencyEndpoints.HeaderName, idempotencyKey ?? Guid.NewGuid().ToString());
        return await Http.SendAsync(request, ct);
    }
}

internal static class ETagValues
{
    public static string Of(HttpResponseMessage response) => response.Headers.ETag?.ToString() ?? throw new AssertFailedException("No ETag.");

    public static EntityTagHeaderValue Parse(string value) => EntityTagHeaderValue.Parse(value);
}
