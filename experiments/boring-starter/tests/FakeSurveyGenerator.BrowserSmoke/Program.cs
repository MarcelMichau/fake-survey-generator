using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Platform.Idempotency;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;
using FakeSurveyGenerator.Surveys.Persistence;
using FakeSurveyGenerator.Testing;

using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
var ct = timeout.Token;
var ui = Path.GetFullPath(args.Length > 0 ? args[0] : "src/client/ui");
var dist = Path.Combine(ui, "dist");
var apiDirectory = Path.GetFullPath(Path.Combine(ui, "../../Hosts/FakeSurveyGenerator.Api"));
if (!File.Exists(Path.Combine(dist, "index.html")))
{
    Console.Error.WriteLine($"Build the UI first: no {Path.Combine(dist, "index.html")}.");
    return 2;
}

await using var sql = await SqlServerFixture.StartAsync<FakeSurveyGenerator.TestAppHost.TestAppHost>(ct);
var settings = new Dictionary<string, string?>(sql.Settings) { ["SurveyAnalysis:Endpoint"] = SystemOneFixture.Endpoint };
await using var api = new ApiFactory(settings).WithWebHostBuilder(builder =>
{
    builder.UseContentRoot(apiDirectory);
    builder.UseWebRoot(dist);
    builder.ConfigureTestServices(services =>
    {
        services.AddSingleton<ISurveyAnalysisTokenProvider, FixtureToken>();
        services.AddHttpClient<ISurveySemanticAnalyzer, DecisionSurveySemanticAnalyzer>().ConfigurePrimaryHttpMessageHandler(() => new SystemOneFixture());
    });
});
api.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
api.StartServer();
await using (var scope = api.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.MigrateAsync(ct);
    await scope.ServiceProvider.GetRequiredService<SurveysDbContext>().Database.MigrateAsync(ct);
}

using var http = api.CreateClient();
string[] scopes = [SurveysPermissions.Read, SurveysPermissions.Write];
var start = new ProcessStartInfo("node") { WorkingDirectory = ui, UseShellExecute = false };
start.ArgumentList.Add("e2e/smoke.mjs");
start.Environment["SMOKE_BASE_URL"] = http.BaseAddress!.ToString();
start.Environment["SMOKE_TOKEN"] = TestTokens.Create(TestCaller.User(scopes) with { Claims = [new("name", "Smoke Owner"), new("email", "smoke.owner@example.test")] });
start.Environment["SMOKE_OTHER_TOKEN"] = TestTokens.Create(TestCaller.User(scopes) with { Claims = [new("name", "Smoke Other"), new("email", "smoke.other@example.test")] });
start.Environment["SMOKE_READ_ONLY_TOKEN"] = TestTokens.Create(TestCaller.User(SurveysPermissions.Read) with { Claims = [new("name", "Smoke Reader"), new("email", "smoke.reader@example.test")] });
using var browser = Process.Start(start) ?? throw new InvalidOperationException("Could not start node.");
try
{
    await browser.WaitForExitAsync(ct);
}
finally
{
    if (!browser.HasExited)
    {
        browser.Kill(entireProcessTree: true);
    }
}

if (browser.ExitCode == 0)
{
    await using var scope = api.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<SurveysDbContext>();
    var surveys = await db.Surveys.CountAsync(ct);
    var published = await db.OutboxMessages.CountAsync(message => message.Type == "surveys.survey-created.v1", ct);
    Console.WriteLine($"SQL after the smoke: {surveys} survey(s) left, {published} SurveyCreatedV1 outbox row(s).");
    if (surveys != 0 || published != 1)
    {
        Console.Error.WriteLine("Expected the deleted survey gone and exactly one SurveyCreatedV1 despite the replayed create.");
        return 1;
    }
}

return browser.ExitCode;

internal sealed class FixtureToken : ISurveyAnalysisTokenProvider
{
    public ValueTask<string> GetTokenAsync(CancellationToken cancellationToken) => ValueTask.FromResult("fixture-token");
}

internal sealed class SystemOneFixture : HttpMessageHandler
{
    public const string Endpoint = "https://systemone.invalid/";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsoluteUri != $"{Endpoint}providers/microsoft/v1/systemone"
            || request.Method != HttpMethod.Post
            || request.Headers.Authorization?.Parameter != "fixture-token"
            || request.Content?.Headers.ContentLength is not > 0)
        {
            throw new InvalidOperationException("Unexpected SystemOne URL, authentication or payload encoding.");
        }

        using var document = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
        var payload = document.RootElement;
        var survey = payload.GetProperty("state").GetProperty("survey");
        if (survey.GetProperty("topic").GetString() == "Provider unavailable")
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        var answers = payload.GetProperty("questions").EnumerateObject().ToDictionary(
            question => question.Name,
            question => question.Name == "response_shape"
                ? (object)new Dictionary<string, object> { ["choice"] = "single_choice", ["confidence"] = 0.97 }
                : new Dictionary<string, object> { ["noul"] = question.Name == "leading" ? 0.93 : 0.5 });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new Dictionary<string, object> { ["answers"] = answers }) };
    }
}
