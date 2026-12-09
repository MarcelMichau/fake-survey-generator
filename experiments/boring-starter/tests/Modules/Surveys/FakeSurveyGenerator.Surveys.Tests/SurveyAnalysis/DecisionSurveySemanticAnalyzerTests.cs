using System.Net;
using System.Text.Json;
using Azure.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;
using static FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis.AnalysisAssert;
using static FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis.AnalysisFakes;

namespace FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis;

[TestClass]
public sealed class DecisionSurveySemanticAnalyzerTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public async Task ProfanityContextFreeDebateAndRiggedVotes_ReturnFunWarnings()
    {
        var analyzer = CreateAnalyzer(new StaticResponseHandler(ValidResponse(0.9, 0.9, 0.8, 0.9)));

        var warnings = Analysis(await analyzer.AnalyzeAsync(DebateRequest(), Ct)).Warnings;

        Assert.AreEqual(
            string.Join("|", "Survey Has Already Voted", "Commitment Issues", "Answer Buffet Is Missing a Course", "Bike Shedding Detected",
                "Audience–Question Plot Twist", "Foul Mouth", "Rigging Advisory", "Two Hats, One Answer"),
            string.Join("|", warnings.Select(warning => warning.Title)));
        Assert.IsFalse(warnings.Any(warning => warning.Code == "question.context_vacuum"));
    }

    [TestMethod]
    public async Task ContextFreeQuestionThatIsNotABikeShed_ReturnsContextVacuum()
    {
        var analyzer = CreateAnalyzer(new StaticResponseHandler(ValidResponse(0.1, 0.9, 0.1, 0.1)));

        var warning = Analysis(await analyzer.AnalyzeAsync(DebateRequest(), Ct)).Warnings.Single(item => item.Code == "question.context_vacuum");

        Assert.AreEqual("Context Vacuum", warning.Title);
        Assert.AreEqual("Best at what? Please provide a goal, a constraint, or at least a vibe.", warning.Message);
    }

    [TestMethod]
    [DataRow(0.74, false)]
    [DataRow(0.75, true)]
    [DataRow(0.8, true)]
    public async Task BikeSheddingSignal_RaisesTheWarningFromTheThreshold(double probability, bool expected)
    {
        var analyzer = CreateAnalyzer(new StaticResponseHandler(ValidResponse(probability, 0.9, 0.1, 0.1)));

        var codes = Analysis(await analyzer.AnalyzeAsync(DebateRequest(), Ct)).Warnings.Select(warning => warning.Code).ToList();

        Assert.AreEqual(expected, codes.Contains("question.bike_shedding"));
        Assert.AreEqual(!expected, codes.Contains("question.context_vacuum"));
    }

    [TestMethod]
    [DataRow(0.75, false)]
    [DataRow(0.85, true)]
    public async Task ContextVacuumProbability_RaisesTheWarningOnlyForStrongSignals(double probability, bool expected)
    {
        var analyzer = CreateAnalyzer(new StaticResponseHandler(ValidResponse(0.1, probability, 0.1, 0.1)));

        var warnings = Analysis(await analyzer.AnalyzeAsync(DebateRequest(), Ct)).Warnings;

        Assert.AreEqual(expected, warnings.Any(warning => warning.Code == "question.context_vacuum"));
    }

    [TestMethod]
    [DataRow(0.05, true)]
    [DataRow(0.15, false)]
    public async Task CoverageProbability_RaisesTheWarningOnlyForClearlyIncompleteOptions(double probability, bool expected)
    {
        var analyzer = CreateAnalyzer(new StaticResponseHandler(ValidResponse(coverageProbability: probability)));

        var warnings = Analysis(await analyzer.AnalyzeAsync(DebateRequest(), Ct)).Warnings;

        Assert.AreEqual(expected, warnings.Any(warning => warning.Code == "options.coverage"));
    }

    [TestMethod]
    [DataRow("rating_or_scale", 0.55, true)]
    [DataRow("open_ended", 0.45, false)]
    [DataRow("unclear", 0.95, false)]
    [DataRow("single_choice", 1.0, false)]
    public async Task ResponseShape_RaisesTheWarningOnlyForAConfidentDifferentShape(string shape, double confidence, bool expected)
    {
        var analyzer = CreateAnalyzer(new StaticResponseHandler(ValidResponse(responseShape: shape, responseShapeConfidence: confidence)));

        var warnings = Analysis(await analyzer.AnalyzeAsync(DebateRequest(), Ct)).Warnings;

        Assert.AreEqual(expected, warnings.Any(warning => warning.Code == "response.shape"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(" ")]
    public async Task MissingEndpoint_ReturnsNotConfiguredWithoutCallingTheProvider(string? endpoint)
    {
        var handler = new ExceptionResponseHandler(new HttpRequestException());
        var tokens = new StaticTokenProvider("entra-token");

        var result = await CreateAnalyzer(handler, endpoint: endpoint, tokenProvider: tokens).AnalyzeAsync(DebateRequest(), Ct);

        Assert.AreEqual("survey-analysis.not.configured", Failure(result));
        Assert.AreEqual(0, handler.RequestCount);
        Assert.AreEqual(0, tokens.RequestCount);
    }

    [TestMethod]
    public async Task Deployment_IsPostedToSystemOneAsTheModel()
    {
        var handler = new StaticResponseHandler(ValidResponse());

        await CreateAnalyzer(handler, deployment: "decision-1-canary").AnalyzeAsync(DebateRequest(), Ct);

        Assert.AreEqual("/providers/microsoft/v1/systemone", handler.LastRequestUri?.AbsolutePath);
        using var body = JsonDocument.Parse(handler.LastBody!);
        Assert.AreEqual("decision-1-canary", body.RootElement.GetProperty("model").GetString());
    }

    [TestMethod]
    public async Task Token_IsSentAsABearerTokenWithAJsonBodyAndContentLength()
    {
        var handler = new StaticResponseHandler(ValidResponse());

        Analysis(await CreateAnalyzer(handler, tokenProvider: new StaticTokenProvider("entra-token")).AnalyzeAsync(DebateRequest(), Ct));

        Assert.AreEqual("Bearer", handler.LastAuthorization?.Scheme);
        Assert.AreEqual("entra-token", handler.LastAuthorization?.Parameter);
        Assert.IsNotNull(handler.LastContentLength);
        Assert.AreEqual("application/json", handler.LastContentType);
    }

    [TestMethod]
    public async Task CredentialUnavailable_ReturnsAuthenticationFailedWithoutCallingTheProvider()
    {
        var handler = new ExceptionResponseHandler(new HttpRequestException());
        var tokens = new StaticTokenProvider(exception: new CredentialUnavailableException("No developer credential is signed in."));

        var result = await CreateAnalyzer(handler, tokenProvider: tokens).AnalyzeAsync(DebateRequest(), Ct);

        Assert.AreEqual("survey-analysis.authentication.failed", Failure(result));
        Assert.AreEqual(0, handler.RequestCount);
    }

    [TestMethod]
    public async Task ProviderFailureStatus_ReturnsRequestFailed() =>
        Assert.AreEqual("survey-analysis.request.failed",
            Failure(await CreateAnalyzer(new StaticResponseHandler("provider unavailable", HttpStatusCode.ServiceUnavailable)).AnalyzeAsync(DebateRequest(), Ct)));

    [TestMethod]
    [DataRow("{not-json")]
    [DataRow("{}")]
    [DataRow("""{"answers":{"response_shape":null}}""")]
    [DataRow("""{"answers":{"response_shape":"single_choice"}}""")]
    [DataRow("""{"answers":{"response_shape":[1,2,3]}}""")]
    [DataRow("""{"answers":{"response_shape":{"choice":"single_choice","confidence":"high"}}}""")]
    [DataRow("""{"answers":{"response_shape":{"choice":7,"confidence":1.0}}}""")]
    public async Task MalformedOrIncompleteAnswers_ReturnInvalidResponse(string body) =>
        Assert.AreEqual("survey-analysis.invalid_response", Failure(await CreateAnalyzer(new StaticResponseHandler(body)).AnalyzeAsync(DebateRequest(), Ct)));

    [TestMethod]
    public async Task ProviderRequestFails_ReturnsRequestFailed() =>
        Assert.AreEqual("survey-analysis.request.failed",
            Failure(await CreateAnalyzer(new ExceptionResponseHandler(new HttpRequestException("network failure"))).AnalyzeAsync(DebateRequest(), Ct)));

    [TestMethod]
    public async Task ProviderRequestTimesOut_ReturnsTimeout() =>
        Assert.AreEqual("survey-analysis.timeout",
            Failure(await CreateAnalyzer(new ExceptionResponseHandler(new OperationCanceledException("request timed out"))).AnalyzeAsync(DebateRequest(), Ct)));

    private static DecisionSurveySemanticAnalyzer CreateAnalyzer(
        HttpMessageHandler handler, string? endpoint = "https://foundry.test/", string deployment = "decision-1", ISurveyAnalysisTokenProvider? tokenProvider = null) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://foundry.test/providers/microsoft/") },
            tokenProvider ?? new StaticTokenProvider(),
            Options.Create(new SurveyAnalysisOptions { Endpoint = endpoint, Deployment = deployment }),
            NullLogger<DecisionSurveySemanticAnalyzer>.Instance);
}
