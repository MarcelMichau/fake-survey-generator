namespace FakeSurveyGenerator.ModuleName.Contracts;

public static class ModuleNameRoles
{
    public const string Auditor = "ModuleName.Auditor";

    public static IReadOnlyList<string> All { get; } = [Auditor];
}
