namespace FakeSurveyGenerator.Surveys.Domain.VoteDistributions;

internal sealed class OneSidedVoteDistribution : IVoteDistribution
{
    public void DistributeVotes(IReadOnlyList<SurveyOption> options, int numberOfRespondents) =>
        options[Random.Shared.Next(0, options.Count)].AddVotes(numberOfRespondents);
}
