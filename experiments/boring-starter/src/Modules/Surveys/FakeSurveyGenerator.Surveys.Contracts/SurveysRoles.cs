namespace FakeSurveyGenerator.Surveys.Contracts;

public static class SurveysRoles
{
    public const string Auditor = "Surveys.Auditor";

    public static IReadOnlyList<string> All { get; } = [Auditor];
}
