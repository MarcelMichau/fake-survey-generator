namespace FakeSurveyGenerator.Application.Infrastructure.SurveyAnalysis;

internal sealed class SurveyAnalysisOptions
{
    public const string SectionName = "SurveyAnalysis";

    public string? Endpoint { get; set; }

    public string Deployment { get; set; } = "decision-1";

    public string? TenantId { get; set; }
}
