using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;

internal sealed class SurveyAnalysisOptions
{
    public const string SectionName = "SurveyAnalysis";

    [Url]
    public string? Endpoint { get; set; }

    [Required]
    public string Deployment { get; set; } = "decision-1";

    public string? TenantId { get; set; }

    [ValidateObjectMembers]
    public SurveyAnalysisResilienceOptions Resilience { get; set; } = new();
}

internal sealed class SurveyAnalysisResilienceOptions
{
    public static readonly TimeSpan DefaultAttemptTimeout = TimeSpan.FromSeconds(55);
    public static readonly TimeSpan DefaultTotalRequestTimeout = TimeSpan.FromSeconds(60);

    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan AttemptTimeout { get; set; } = DefaultAttemptTimeout;

    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan TotalRequestTimeout { get; set; } = DefaultTotalRequestTimeout;

    [Range(typeof(TimeSpan), "00:00:01", "00:30:00")]
    public TimeSpan CircuitBreakerSamplingDuration { get; set; } = TimeSpan.FromSeconds(120);

    [Range(2, 1000)]
    public int CircuitBreakerMinimumThroughput { get; set; } = 100;

    [Range(0.0, 1.0)]
    public double CircuitBreakerFailureRatio { get; set; } = 0.1;

    [Range(1, 1000)]
    public int ConcurrencyLimit { get; set; } = 8;
}

[OptionsValidator]
internal sealed partial class SurveyAnalysisOptionsValidator : IValidateOptions<SurveyAnalysisOptions>;
