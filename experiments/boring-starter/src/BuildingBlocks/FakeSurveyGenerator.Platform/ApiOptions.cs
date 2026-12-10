using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Platform;

public sealed class ApiOptions
{
    public const string SectionName = "Api";

    public ApiDocsOptions Docs { get; set; } = new();

    [ValidateObjectMembers]
    public ApiRateLimitOptions RateLimiting { get; set; } = new();

    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
}

public sealed class ApiDocsOptions
{
    public bool Enabled { get; set; }

    public ApiDocsOAuthOptions OAuth { get; set; } = new();
}

public sealed class ApiDocsOAuthOptions
{
    public string? ClientId { get; set; }

    public string? ScopePrefix { get; set; }

    [Url]
    public string? Authority { get; set; }
}

public sealed class ApiRateLimitOptions
{
    [Range(1, 1_000_000)]
    public int TokenLimit { get; set; } = 100;

    [Range(1, 1_000_000)]
    public int TokensPerPeriod { get; set; } = 100;

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan ReplenishmentPeriod { get; set; } = TimeSpan.FromSeconds(10);
}

[OptionsValidator]
internal sealed partial class ApiOptionsValidator : IValidateOptions<ApiOptions>;
