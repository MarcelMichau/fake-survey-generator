using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public sealed class AnalysisTests
{
    private static AnalysisApiFactory? s_api;

    public TestContext TestContext { get; set; } = null!;

    private static AnalysisApiFactory Api => s_api ?? throw new InvalidOperationException("Not started.");

    private CancellationToken Ct => TestContext.CancellationToken;

    [ClassInitialize]
    public static void Start(TestContext context) => s_api = new AnalysisApiFactory(SurveysApi.SqlSettings);

    [ClassCleanup]
    public static async Task StopAsync()
    {
        if (s_api is not null)
        {
            await s_api.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task Analyze_DeterministicProvider_ReturnsTheWarningsAboveTheirThresholds()
    {
        using var caller = SurveyCaller.New(Api);
        var draft = new NewSurvey("Which programming language is the best?", 10, "Developers", [new("C#", 3), new("C Sharp")]);

        using var response = await caller.AnalyzeAsync(draft, Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
        var analysis = JsonElement.Parse(await response.Content.ReadAsStringAsync(Ct));
        var codes = analysis.GetProperty("warnings").EnumerateArray().Select(warning => warning.GetProperty("code").GetString()).ToList();
        Assert.AreEqual("question.leading,options.multiple,options.coverage,question.bike_shedding,results.rigged,options.duplicate.0.1", string.Join(',', codes));
        Assert.AreEqual("single_choice", analysis.GetProperty("responseShape").GetString());
        Assert.AreEqual(1, SystemOneFake.Requests);
    }

    [TestMethod]
    public async Task Analyze_ProviderFailure_Returns503WithTheAnalysisCode()
    {
        using var caller = SurveyCaller.New(Api);

        using var response = await caller.AnalyzeAsync(new NewSurvey(SystemOneFake.FailingTopic, 10, "Developers", [new("A"), new("B")]), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.ServiceUnavailable, "survey-analysis.request.failed", response);
    }

    [TestMethod]
    public async Task Analyze_MoreThanTwentyOptions_Returns400()
    {
        using var caller = SurveyCaller.New(Api);
        var draft = new NewSurvey("Too many?", 10, "Developers", [.. Enumerable.Range(1, 21).Select(i => new NewOption($"Option {i}"))]);

        using var response = await caller.AnalyzeAsync(draft, Ct);

        var problem = await HttpAssert.ProblemAsync(HttpStatusCode.BadRequest, code: null, response);
        Assert.IsTrue(problem.GetProperty("errors").EnumerateObject().Any(error => error.Name.Equals("SurveyOptions", StringComparison.OrdinalIgnoreCase)), problem.ToString());
    }

    [TestMethod]
    public async Task Analyze_ReadOnlyTokenOrServiceCaller_Returns403()
    {
        using var reader = Api.CreateClient(TestCaller.User(SurveysPermissions.Read) with { Claims = [new("name", "Reader"), new("email", "reader@example.test")] });
        using var service = Api.CreateServiceClient(Modularity.Permissions.AppRoleFor(SurveysPermissions.Write));

        using var readOnly = await Post(reader);
        using var asService = await Post(service);

        Assert.AreEqual(HttpStatusCode.Forbidden, readOnly.StatusCode);
        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-required", asService);

        async Task<HttpResponseMessage> Post(HttpClient client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/surveys/analysis") { Content = JsonContent.Create(new NewSurvey("Tabs?", 1, "Developers", [new("Tabs")])) };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            return await client.SendAsync(request, Ct);
        }
    }

    [TestMethod]
    public void AnalyzeEndpoint_HasTheExtendedDeadline()
    {
        var endpoint = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Single(candidate => candidate.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "AnalyzeSurvey");

        var timeout = endpoint.Metadata.GetMetadata<RequestTimeoutPolicy>()?.Timeout ?? endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.Timeout;

        Assert.AreEqual(AnalyzeSurveyEndpoint.Deadline, timeout);
    }

    private sealed class AnalysisApiFactory(IReadOnlyDictionary<string, string?> settings)
        : ApiFactory(new Dictionary<string, string?>(settings) { ["SurveyAnalysis:Endpoint"] = "https://systemone.test/" })
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ISurveyAnalysisTokenProvider, FixedTokenProvider>();
                services.AddHttpClient<ISurveySemanticAnalyzer, DecisionSurveySemanticAnalyzer>().ConfigurePrimaryHttpMessageHandler(() => new SystemOneFake());
            });
        }
    }

    private sealed class FixedTokenProvider : ISurveyAnalysisTokenProvider
    {
        public ValueTask<string> GetTokenAsync(CancellationToken cancellationToken) => ValueTask.FromResult("test-token");
    }

    private sealed class SystemOneFake : HttpMessageHandler
    {
        public const string FailingTopic = "provider-failure";

        private static int s_requests;

        public static int Requests => s_requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (body.Contains(FailingTopic, StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            Interlocked.Increment(ref s_requests);
            const string answers = """
                {"answers":{
                  "response_shape":{"choice":"single_choice","confidence":0.97},
                  "leading":{"noul":0.71},"multiple_choice":{"noul":0.7},"coverage":{"noul":0.1},
                  "bike_shedding":{"noul":0.75},"context_vacuum":{"noul":0.95},
                  "audience_plot_twist":{"noul":0.69},"profanity":{"noul":0.2},
                  "duplicate_0_1":{"noul":0.75}}}
                """;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answers, Encoding.UTF8, "application/json") };
        }
    }
}
