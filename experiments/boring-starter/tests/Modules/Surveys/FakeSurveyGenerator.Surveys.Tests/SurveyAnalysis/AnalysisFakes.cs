using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;
using FakeSurveyGenerator.Surveys.Features.CreateSurvey;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;

namespace FakeSurveyGenerator.Surveys.Tests.SurveyAnalysis;

internal static class AnalysisFakes
{
    public static AnalyzeSurveyRequest DebateRequest() => new(
        "Which programming language is the best?",
        "Overcaffeinated developers",
        [new SurveyOptionRequest("Absolutely", 3), new SurveyOptionRequest("Obviously")]);

    public static AnalyzeSurveyRequest TabsRequest() => new("Tabs or spaces?", "Developers", [new SurveyOptionRequest("Tabs"), new SurveyOptionRequest("Spaces")]);

    public static string ValidResponse(
        double bikeSheddingProbability = 0.1,
        double contextVacuumProbability = 0.1,
        double audiencePlotTwistProbability = 0.1,
        double profanityProbability = 0.1,
        string responseShape = "single_choice",
        double responseShapeConfidence = 1.0,
        double coverageProbability = 0.05) =>
        JsonSerializer.Serialize(new Dictionary<string, Dictionary<string, Dictionary<string, object>>>
        {
            ["answers"] = new()
            {
                ["response_shape"] = new() { ["choice"] = responseShape, ["confidence"] = responseShapeConfidence },
                ["leading"] = Noul(0.9),
                ["multiple_choice"] = Noul(0.9),
                ["coverage"] = Noul(coverageProbability),
                ["bike_shedding"] = Noul(bikeSheddingProbability),
                ["context_vacuum"] = Noul(contextVacuumProbability),
                ["audience_plot_twist"] = Noul(audiencePlotTwistProbability),
                ["profanity"] = Noul(profanityProbability),
                ["duplicate_0_1"] = Noul(0.9),
            },
        });

    private static Dictionary<string, object> Noul(double value) => new() { ["noul"] = value };
}

internal sealed class StaticResponseHandler(string response, HttpStatusCode statusCode = HttpStatusCode.OK) : HttpMessageHandler
{
    public AuthenticationHeaderValue? LastAuthorization { get; private set; }
    public long? LastContentLength { get; private set; }
    public string? LastContentType { get; private set; }
    public Uri? LastRequestUri { get; private set; }
    public string? LastBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastAuthorization = request.Headers.Authorization;
        LastContentLength = request.Content?.Headers.ContentLength;
        LastContentType = request.Content?.Headers.ContentType?.MediaType;
        LastRequestUri = request.RequestUri;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(statusCode) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
    }
}

internal sealed class ExceptionResponseHandler(Exception exception) : HttpMessageHandler
{
    public int RequestCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestCount++;
        return Task.FromException<HttpResponseMessage>(exception);
    }
}

internal sealed class RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    private int _requestCount;

    public int RequestCount => _requestCount;

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task<HttpResponseMessage> WaitForCancellation(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);
        Started.TrySetResult();
        return send(request, cancellationToken);
    }
}

internal sealed class StalledContent : HttpContent
{
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsDisposed { get; private set; }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        Started.TrySetResult();
        return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}

internal sealed class StaticTokenProvider(string token = "test-token", Exception? exception = null) : ISurveyAnalysisTokenProvider
{
    public int RequestCount { get; private set; }

    public StaticTokenProvider()
        : this("test-token")
    {
    }

    public ValueTask<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        RequestCount++;
        return exception is null ? ValueTask.FromResult(token) : ValueTask.FromException<string>(exception);
    }
}

internal static class AnalysisAssert
{
    public static SurveyAnalysisModel Analysis(AnalysisResult result) => result switch
    {
        SurveyAnalysisModel analysis => analysis,
        AnalysisUnavailable unavailable => throw new AssertFailedException($"Expected an analysis, got {unavailable.Code}."),
    };

    public static string Failure(AnalysisResult result) => result switch
    {
        AnalysisUnavailable unavailable => unavailable.Code,
        SurveyAnalysisModel => throw new AssertFailedException("Expected a failure, got an analysis."),
    };
}
