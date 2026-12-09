namespace FakeSurveyGenerator.ModuleName.Contracts;

public static class ModuleNamePermissions
{
    public const string Read = "ModuleName.Read";
    public const string Write = "ModuleName.Write";

    public const string AuditRead = "ModuleName.Audit.Read";

    public static IReadOnlyList<string> All { get; } = [Read, Write, AuditRead];
}
