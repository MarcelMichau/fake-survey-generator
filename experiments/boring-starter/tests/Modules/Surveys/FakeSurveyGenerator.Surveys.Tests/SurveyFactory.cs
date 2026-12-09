using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain;

namespace FakeSurveyGenerator.Surveys.Tests;

internal static class SurveyFactory
{
    public static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    public static User Owner() => User.Register("owner-subject", "Owner", "owner@example.test", Now) switch
    {
        User user => user,
        RuleBrokenError broken => throw new AssertFailedException(broken.Detail),
    };

    public static CreateSurveyOutcome Create(int respondents, params NewSurveyOption[] options) =>
        Survey.Create(Owner(), "Tabs or spaces?", "Developers", respondents, options, Now);

    public static CreateSurveyOutcome CreateOneSided(int respondents, params NewSurveyOption[] options) =>
        Survey.Create(Owner(), "Tabs or spaces?", "Developers", respondents, options, Now, VoteDistribution.OneSided);

    public static Survey Created(CreateSurveyOutcome outcome) => outcome switch
    {
        Survey survey => survey,
        RuleBrokenError broken => throw new AssertFailedException($"Expected a survey, got {broken.Code}: {broken.Detail}"),
    };

    public static RuleBrokenError Broken(CreateSurveyOutcome outcome) => outcome switch
    {
        RuleBrokenError broken => broken,
        Survey => throw new AssertFailedException("Expected a broken rule, got a survey."),
    };

    public static void AssertVotes(Survey survey, params int[] expected) =>
        Assert.AreEqual(string.Join(',', expected), string.Join(',', survey.Options.Select(option => option.NumberOfVotes)));

    public static NewSurveyOption Option(string text, int preferred = 0) => new(text, preferred);
}
