using System.ComponentModel.DataAnnotations;

namespace FakeSurveyGenerator.Surveys.Features.CreateSurvey;

internal sealed record CreateSurveyRequest(
    [property: Required, StringLength(SurveyLimits.MaximumTextLength)] string SurveyTopic,
    [property: Range(1, SurveyLimits.MaximumRespondents)] int NumberOfRespondents,
    [property: Required, StringLength(SurveyLimits.MaximumTextLength)] string RespondentType,
    [property: Required, MinLength(1), MaxLength(SurveyLimits.MaximumOptions)] IReadOnlyList<SurveyOptionRequest> SurveyOptions);

internal sealed record SurveyOptionRequest(
    [property: Required, StringLength(SurveyLimits.MaximumTextLength)] string OptionText,
    int PreferredNumberOfVotes = 0);
