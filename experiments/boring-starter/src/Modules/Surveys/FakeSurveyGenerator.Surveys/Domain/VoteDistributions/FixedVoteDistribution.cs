namespace FakeSurveyGenerator.Surveys.Domain.VoteDistributions;

internal sealed class FixedVoteDistribution : IVoteDistribution
{
    public void DistributeVotes(IReadOnlyList<SurveyOption> options, int numberOfRespondents)
    {
        foreach (var option in options)
        {
            option.AddVotes(option.PreferredNumberOfVotes);
        }
    }
}
