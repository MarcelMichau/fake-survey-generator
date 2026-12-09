using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Surveys.Domain;

internal sealed record NewSurveyOption(string OptionText, int PreferredNumberOfVotes = 0);

internal sealed class SurveyOption
{
    private SurveyOption()
    {
    }

    internal SurveyOption(NonEmptyString optionText, int preferredNumberOfVotes)
    {
        OptionText = optionText;
        PreferredNumberOfVotes = preferredNumberOfVotes;
    }

    [PersonalData]
    public NonEmptyString OptionText { get; private set; } = null!;

    public int NumberOfVotes { get; private set; }

    public int PreferredNumberOfVotes { get; private set; }

    public bool IsRigged => PreferredNumberOfVotes > 0;

    internal void AddVote() => NumberOfVotes++;

    internal void AddVotes(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        NumberOfVotes = checked(NumberOfVotes + count);
    }
}
