using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Modularity.Jobs;

namespace FakeSurveyGenerator.Platform.Jobs;

internal sealed class SmokeTestOptions
{
    public const string SectionName = "Smoke";

    [Required]
    public Uri? ApiBaseAddress { get; set; }

    public string? ProtectedPath { get; set; }
}

[OptionsValidator]
internal sealed partial class SmokeTestOptionsValidator : IValidateOptions<SmokeTestOptions>;

internal sealed partial class SmokeTest(HttpClient http, IOptions<SmokeTestOptions> options, ILogger<SmokeTest> logger) : IJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var passed = await CheckAsync("/health/ready", HttpStatusCode.OK, cancellationToken);
        if (string.IsNullOrEmpty(options.Value.ProtectedPath))
        {
            LogNoProtectedPath(logger);
        }
        else
        {
            passed &= await CheckAsync(options.Value.ProtectedPath, HttpStatusCode.Unauthorized, cancellationToken);
        }

        LogResult(logger, passed ? "passed" : "failed");
        return passed ? 0 : 1;
    }

    private async Task<bool> CheckAsync(string path, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
            var passed = response.StatusCode == expected;
            LogCheck(logger, path, (int)response.StatusCode, (int)expected, passed ? "passed" : "failed");
            return passed;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogCheckError(logger, exception, path);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Smoke check GET {Path}: {Status}, expected {Expected}: {Outcome}.")]
    private static partial void LogCheck(ILogger logger, string path, int status, int expected, string outcome);

    [LoggerMessage(Level = LogLevel.Error, Message = "Smoke check GET {Path} failed.")]
    private static partial void LogCheckError(ILogger logger, Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Smoke:ProtectedPath is empty, so the 401-without-token check was skipped. Set it to a module's GET endpoint.")]
    private static partial void LogNoProtectedPath(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Smoke test {Outcome}.")]
    private static partial void LogResult(ILogger logger, string outcome);
}

internal static class SmokeTestRegistration
{
    public static void Configure(IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<SmokeTestOptions>().BindConfiguration(SmokeTestOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<SmokeTestOptions>, SmokeTestOptionsValidator>();
        builder.Services.AddHttpClient<SmokeTest>((provider, client) =>
            client.BaseAddress = provider.GetRequiredService<IOptions<SmokeTestOptions>>().Value.ApiBaseAddress);
        builder.Services.Configure<HttpStandardResilienceOptions>($"{nameof(SmokeTest)}-standard", resilience =>
        {
            resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(30);
            resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(90);   // at least twice the attempt timeout
            resilience.Retry.MaxRetryAttempts = 6;
            resilience.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(3);
        });
    }
}
