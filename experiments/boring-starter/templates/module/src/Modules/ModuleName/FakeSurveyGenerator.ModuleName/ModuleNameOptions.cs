using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.ModuleName;

internal sealed class ModuleNameOptions
{
    public const string SectionName = "ModuleName";
}

internal sealed class ModuleNameOptionsValidator : IValidateOptions<ModuleNameOptions>
{
    public ValidateOptionsResult Validate(string? name, ModuleNameOptions options) => ValidateOptionsResult.Success;
}
