using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Surveys.Domain;

internal static class SurveyErrors
{
    public static RuleBrokenError NoRespondents() =>
        new("surveys.no-respondents", "Survey should have at least one respondent");

    public static RuleBrokenError NoOptions() =>
        new("surveys.no-options", "Cannot calculate the outcome of a Survey with no Options");

    public static RuleBrokenError DuplicateOption() =>
        new("surveys.duplicate-option", "Duplicate survey option.");

    public static RuleBrokenError NegativePreferredVotes(int preferred) =>
        new("surveys.negative-preferred-votes", $"Preferred number of votes cannot be negative: {preferred}");

    public static RuleBrokenError PreferredVotesExceedRespondents(int preferred, int respondents) =>
        new("surveys.preferred-votes-exceed-respondents",
            $"Preferred number of votes: {preferred} is higher than the number of respondents: {respondents}");

    public static RuleBrokenError TotalPreferredVotesExceedRespondents(long total, int respondents) =>
        new("surveys.total-preferred-votes-exceed-respondents",
            $"Total preferred number of votes: {total} is higher than the number of respondents: {respondents}");
}
