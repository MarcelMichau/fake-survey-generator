namespace FakeSurveyGenerator.Surveys.Domain.VoteDistributions;

internal sealed class RandomVoteDistribution : IVoteDistribution
{
    public void DistributeVotes(IReadOnlyList<SurveyOption> options, int numberOfRespondents)
    {
        for (var i = 0; i < numberOfRespondents; i++)
        {
            options[Random.Shared.Next(0, options.Count)].AddVote();
        }
    }
}
