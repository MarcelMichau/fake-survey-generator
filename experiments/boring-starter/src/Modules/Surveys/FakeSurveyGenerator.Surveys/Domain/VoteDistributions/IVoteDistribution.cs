namespace FakeSurveyGenerator.Surveys.Domain.VoteDistributions;

internal interface IVoteDistribution
{
    void DistributeVotes(IReadOnlyList<SurveyOption> options, int numberOfRespondents);
}
