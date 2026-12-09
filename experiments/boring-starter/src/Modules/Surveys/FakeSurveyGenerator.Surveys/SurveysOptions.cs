using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Surveys;

internal sealed class SurveysOptions
{
    public const string SectionName = "Surveys";
}

/// <summary>
/// Validates <see cref="SurveysOptions"/> on start. With no properties there's nothing to check yet. Once the class has
/// one, replace this with the generated validator, which checks the data annotations (it refuses a class without
/// properties, SYSLIB1203):
/// <c>[OptionsValidator] internal sealed partial class SurveysOptionsValidator : IValidateOptions&lt;SurveysOptions&gt;;</c>
/// </summary>
internal sealed class SurveysOptionsValidator : IValidateOptions<SurveysOptions>
{
    public ValidateOptionsResult Validate(string? name, SurveysOptions options) => ValidateOptionsResult.Success;
}
