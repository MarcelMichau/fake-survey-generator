using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Surveys;

internal sealed class SurveysOptions
{
    public const string SectionName = "Surveys";
}

internal sealed class SurveysOptionsValidator : IValidateOptions<SurveysOptions>
{
    public ValidateOptionsResult Validate(string? name, SurveysOptions options) => ValidateOptionsResult.Success;
}
