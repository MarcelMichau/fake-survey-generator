using System.Text.Json;
using System.Text.Json.Serialization;

namespace FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;

internal sealed record SurveyAnalysisWarningModel
{
    public required string Code { get; init; }
    public required string Title { get; init; }
    public required string Message { get; init; }
    public required double Probability { get; init; }
}

internal sealed record SurveyAnalysisModel
{
    public required string ResponseShape { get; init; }
    public required double ResponseShapeConfidence { get; init; }
    public required double LeadingProbability { get; init; }
    public required double MultipleChoiceProbability { get; init; }
    public required double CoverageProbability { get; init; }
    public required List<SurveyAnalysisWarningModel> Warnings { get; init; }
}

internal sealed record AnalysisUnavailable(string Code, string Detail);

internal union AnalysisResult(SurveyAnalysisModel, AnalysisUnavailable);

internal interface ISurveySemanticAnalyzer
{
    Task<AnalysisResult> AnalyzeAsync(AnalyzeSurveyRequest command, CancellationToken cancellationToken);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(AnalyzeSurveyRequest))]
[JsonSerializable(typeof(SurveyAnalysisModel))]
internal sealed partial class SurveyAnalysisJsonContext : JsonSerializerContext;
