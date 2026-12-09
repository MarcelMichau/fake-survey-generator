namespace FakeSurveyGenerator.ModuleName.Domain;

internal readonly record struct ModuleNameItemId(Guid Value)
{
    public static ModuleNameItemId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
