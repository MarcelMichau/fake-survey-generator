using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;
using static FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis.AnalysisAssert;
using static FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis.AnalysisFakes;

namespace FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis;

[TestClass]
public sealed class SurveyAnalysisResilienceTests
{
    private static readonly Dictionary<string, string?> s_shortTimeouts = new()
    {
        ["SurveyAnalysis:Resilience:AttemptTimeout"] = "00:00:01",
        ["SurveyAnalysis:Resilience:TotalRequestTimeout"] = "00:00:05",
        ["SurveyAnalysis:Resilience:CircuitBreakerSamplingDuration"] = "00:00:02",
    };

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public void Deadlines_AttemptFitsTheEndpointDeadlineWhichFitsTheIdempotencyLease()
    {
        Assert.IsLessThan(AnalyzeSurveyEndpoint.Deadline, SurveyAnalysisResilienceOptions.DefaultAttemptTimeout,
            "A provider attempt times out (503) before the endpoint deadline (504) cuts it off.");
        Assert.IsLessThan(IdempotencyEndpoints.Lease, AnalyzeSurveyEndpoint.Deadline,
            "The request finishes before its idempotency lease lapses, so a retry with the same key can't run the analysis twice.");
    }

    [TestMethod]
    public void Pipeline_DisablesRetriesForThePostAndTheClientTimeout()
    {
        using var host = CreateHost(new RecordingHandler(RecordingHandler.WaitForCancellation));

        var options = host.Services.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get($"{nameof(ISurveySemanticAnalyzer)}-standard");
        using var client = host.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(ISurveySemanticAnalyzer));

        Assert.AreEqual(SurveyAnalysisResilienceOptions.DefaultAttemptTimeout, options.AttemptTimeout.Timeout);
        Assert.AreEqual(SurveyAnalysisResilienceOptions.DefaultTotalRequestTimeout, options.TotalRequestTimeout.Timeout);
        Assert.AreEqual(8, options.RateLimiter.DefaultRateLimiterOptions.PermitLimit);
        Assert.AreEqual(0, options.RateLimiter.DefaultRateLimiterOptions.QueueLimit);
        Assert.AreEqual(Timeout.InfiniteTimeSpan, client.Timeout);
    }

    [TestMethod]
    public async Task InheritedResilience_ProviderFails_PostIsSentOnce()
    {
        using var handler = new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using var host = CreateHost(handler);

        var result = await host.Services.GetRequiredService<ISurveySemanticAnalyzer>().AnalyzeAsync(TabsRequest(), Ct);

        Assert.AreEqual("survey-analysis.request.failed", Failure(result));
        Assert.AreEqual(1, handler.RequestCount);
    }

    [TestMethod]
    public async Task SlowProvider_AttemptTimesOut_ReturnsTimeoutWithoutRetrying()
    {
        using var handler = new RecordingHandler(RecordingHandler.WaitForCancellation);
        using var host = CreateHost(handler, s_shortTimeouts);

        var result = await host.Services.GetRequiredService<ISurveySemanticAnalyzer>().AnalyzeAsync(TabsRequest(), Ct);

        Assert.AreEqual("survey-analysis.timeout", Failure(result));
        Assert.AreEqual(1, handler.RequestCount);
    }

    [TestMethod]
    public async Task StalledResponseBody_AttemptTimesOut_ReturnsTimeoutWithoutRetrying()
    {
        using var content = new StalledContent();
        using var handler = new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var host = CreateHost(handler, s_shortTimeouts);

        var result = await host.Services.GetRequiredService<ISurveySemanticAnalyzer>().AnalyzeAsync(TabsRequest(), Ct);

        Assert.AreEqual("survey-analysis.timeout", Failure(result));
        Assert.AreEqual(1, handler.RequestCount);
        Assert.IsTrue(content.IsDisposed);
    }

    [TestMethod]
    [DataRow("00:01:00", "00:01:00")]
    [DataRow("00:01:01", "00:01:00")]
    [DataRow(null, "00:00:55")]
    [DataRow("00:01:00", null)]
    public void AttemptTimeoutNotShorterThanTotal_IsRejected(string? attempt, string? total)
    {
        using var handler = new RecordingHandler(RecordingHandler.WaitForCancellation);
        var settings = new Dictionary<string, string?>();
        if (attempt is not null)
        {
            settings["SurveyAnalysis:Resilience:AttemptTimeout"] = attempt;
        }

        if (total is not null)
        {
            settings["SurveyAnalysis:Resilience:TotalRequestTimeout"] = total;
        }

        using var host = CreateHost(handler, settings);

        Assert.ThrowsExactly<OptionsValidationException>(() => host.Services.GetRequiredService<IOptions<SurveyAnalysisOptions>>().Value);
        Assert.AreEqual(0, handler.RequestCount);
    }

    [TestMethod]
    public async Task CallerCancellation_Propagates()
    {
        using var handler = new RecordingHandler(RecordingHandler.WaitForCancellation);
        using var host = CreateHost(handler);
        using var cancellation = new CancellationTokenSource();
        var analysis = host.Services.GetRequiredService<ISurveySemanticAnalyzer>().AnalyzeAsync(TabsRequest(), cancellation.Token);
        await handler.Started.Task;

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await analysis);
        Assert.AreEqual(1, handler.RequestCount);
    }

    [TestMethod]
    public async Task FailedProvider_CircuitOpens_FurtherCallsAreRejected()
    {
        using var handler = new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        using var host = CreateHost(handler, new Dictionary<string, string?>
        {
            ["SurveyAnalysis:Resilience:CircuitBreakerMinimumThroughput"] = "2",
            ["SurveyAnalysis:Resilience:CircuitBreakerFailureRatio"] = "0.5",
        });
        var analyzer = host.Services.GetRequiredService<ISurveySemanticAnalyzer>();
        await analyzer.AnalyzeAsync(TabsRequest(), Ct);
        await analyzer.AnalyzeAsync(TabsRequest(), Ct);

        var result = await analyzer.AnalyzeAsync(TabsRequest(), Ct);

        Assert.AreEqual("survey-analysis.unavailable", Failure(result));
        Assert.AreEqual(2, handler.RequestCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StalledProvider_CircuitOpens_FurtherCallsAreRejected(bool stallBody)
    {
        using var handler = new RecordingHandler(stallBody
            ? (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StalledContent() })
            : RecordingHandler.WaitForCancellation);
        using var host = CreateHost(handler, new Dictionary<string, string?>
        {
            ["SurveyAnalysis:Resilience:AttemptTimeout"] = "00:00:01",
            ["SurveyAnalysis:Resilience:TotalRequestTimeout"] = "00:00:05",
            ["SurveyAnalysis:Resilience:CircuitBreakerSamplingDuration"] = "00:00:10",
            ["SurveyAnalysis:Resilience:CircuitBreakerMinimumThroughput"] = "2",
            ["SurveyAnalysis:Resilience:CircuitBreakerFailureRatio"] = "0.5",
        });
        var analyzer = host.Services.GetRequiredService<ISurveySemanticAnalyzer>();

        var first = await analyzer.AnalyzeAsync(TabsRequest(), Ct);
        var second = await analyzer.AnalyzeAsync(TabsRequest(), Ct);
        var rejected = await analyzer.AnalyzeAsync(TabsRequest(), Ct);

        Assert.AreEqual("survey-analysis.timeout", Failure(first));
        Assert.AreEqual("survey-analysis.timeout", Failure(second));
        Assert.AreEqual("survey-analysis.unavailable", Failure(rejected));
        Assert.AreEqual(2, handler.RequestCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConcurrencyLimitReached_ReturnsBusyWithoutCallingTheProvider(bool stallBody)
    {
        using var content = new StalledContent();
        using var handler = new RecordingHandler(stallBody
            ? (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content.IsDisposed ? new StalledContent() : content })
            : RecordingHandler.WaitForCancellation);
        using var host = CreateHost(handler, new Dictionary<string, string?> { ["SurveyAnalysis:Resilience:ConcurrencyLimit"] = "1" });
        var analyzer = host.Services.GetRequiredService<ISurveySemanticAnalyzer>();
        using var cancellation = new CancellationTokenSource();
        var inFlight = analyzer.AnalyzeAsync(TabsRequest(), cancellation.Token);
        await (stallBody ? content.Started.Task : handler.Started.Task).WaitAsync(TimeSpan.FromSeconds(5), Ct);

        var other = host.Services.GetRequiredService<ISurveySemanticAnalyzer>();
        var result = await other.AnalyzeAsync(TabsRequest(), Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct);
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await inFlight);

        Assert.AreEqual("survey-analysis.busy", Failure(result));
        Assert.AreEqual(1, handler.RequestCount);
        if (stallBody)
        {
            Assert.IsTrue(content.IsDisposed);
        }

        using var nextCancellation = new CancellationTokenSource();
        var next = other.AnalyzeAsync(TabsRequest(), nextCancellation.Token);
        Assert.AreEqual(2, handler.RequestCount);
        await nextCancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await next);
    }

    private static IHost CreateHost(HttpMessageHandler handler, Dictionary<string, string?>? settings = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["SurveyAnalysis:Endpoint"] = "https://foundry.test/" });
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        builder.Services.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        builder.AddSurveyAnalysisConfiguration();
        builder.Services.AddSingleton<ISurveyAnalysisTokenProvider, StaticTokenProvider>();
        builder.Services.AddHttpClient<ISurveySemanticAnalyzer, DecisionSurveySemanticAnalyzer>().ConfigurePrimaryHttpMessageHandler(() => handler);
        return builder.Build();
    }
}
