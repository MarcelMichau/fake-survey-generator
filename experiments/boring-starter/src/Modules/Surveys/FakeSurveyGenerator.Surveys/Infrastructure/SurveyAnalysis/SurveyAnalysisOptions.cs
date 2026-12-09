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
}

[OptionsValidator]
internal sealed partial class SurveyAnalysisOptionsValidator : IValidateOptions<SurveyAnalysisOptions>;
