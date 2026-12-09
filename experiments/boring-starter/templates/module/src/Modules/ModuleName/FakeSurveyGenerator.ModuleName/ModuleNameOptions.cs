using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.ModuleName;

internal sealed class ModuleNameOptions
{
    public const string SectionName = "ModuleName";
}

/// <summary>
/// Validates <see cref="ModuleNameOptions"/> on start. With no properties there's nothing to check yet. Once the class has
/// one, replace this with the generated validator, which checks the data annotations (it refuses a class without
/// properties, SYSLIB1203):
/// <c>[OptionsValidator] internal sealed partial class ModuleNameOptionsValidator : IValidateOptions&lt;ModuleNameOptions&gt;;</c>
/// </summary>
internal sealed class ModuleNameOptionsValidator : IValidateOptions<ModuleNameOptions>
{
    public ValidateOptionsResult Validate(string? name, ModuleNameOptions options) => ValidateOptionsResult.Success;
}
