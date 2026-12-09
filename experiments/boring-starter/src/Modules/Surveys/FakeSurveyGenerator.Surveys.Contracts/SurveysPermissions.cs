namespace FakeSurveyGenerator.Surveys.Contracts;

public static class SurveysPermissions
{
    public const string Read = "Surveys.Read";
    public const string Write = "Surveys.Write";

    public const string AuditRead = "Surveys.Audit.Read";

    public static IReadOnlyList<string> All { get; } = [Read, Write, AuditRead];
}
