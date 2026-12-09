using System.ComponentModel.DataAnnotations;
using FakeSurveyGenerator.Surveys.Features.CreateSurvey;

namespace FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;

internal sealed record AnalyzeSurveyRequest(
    [property: Required, StringLength(SurveyLimits.MaximumTextLength)] string SurveyTopic,
    [property: Required, StringLength(SurveyLimits.MaximumTextLength)] string RespondentType,
    [property: Required, MinLength(1), MaxLength(SurveyLimits.MaximumOptionsForAnalysis)] IReadOnlyList<SurveyOptionRequest> SurveyOptions);
