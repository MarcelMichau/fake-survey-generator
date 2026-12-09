using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Surveys.Domain.Events;
using FakeSurveyGenerator.Surveys.Domain.VoteDistributions;

namespace FakeSurveyGenerator.Surveys.Domain;

internal union CreateSurveyOutcome(Survey, RuleBrokenError);

internal sealed class Survey : AggregateRoot
{
    private readonly List<SurveyOption> _options = [];

    private Survey()
    {
    }

    private Survey(int ownerId, NonEmptyString topic, NonEmptyString respondentType, int numberOfRespondents, DateTimeOffset createdOn)
    {
        OwnerId = ownerId;
        Topic = topic;
        RespondentType = respondentType;
        NumberOfRespondents = numberOfRespondents;
        CreatedOn = createdOn;
    }

    public int Id { get; private set; }

    public int OwnerId { get; private set; }

    [PersonalData]
    public NonEmptyString Topic { get; private set; } = null!;

    [PersonalData]
    public NonEmptyString RespondentType { get; private set; } = null!;

    public int NumberOfRespondents { get; private set; }

    public DateTimeOffset CreatedOn { get; private set; }

    public IReadOnlyList<SurveyOption> Options => _options;

    public bool IsRigged => _options.Any(option => option.IsRigged);

    public static CreateSurveyOutcome Create(
        User owner,
        string? topic,
        string? respondentType,
        int numberOfRespondents,
        IReadOnlyList<NewSurveyOption> options,
        DateTimeOffset createdOn,
        VoteDistribution distribution = VoteDistribution.Automatic)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(options);

        if (NonEmptyString.Create(topic, "Survey topic") is RuleBrokenError noTopic)
        {
            return noTopic;
        }

        if (NonEmptyString.Create(respondentType, "Respondent type") is RuleBrokenError noRespondentType)
        {
            return noRespondentType;
        }

        if (numberOfRespondents < 1)
        {
            return SurveyErrors.NoRespondents();
        }

        var survey = new Survey(owner.Id, NonEmptyString.Restore(topic!), NonEmptyString.Restore(respondentType!), numberOfRespondents, createdOn);
        foreach (var option in options)
        {
            if (survey.AddOption(option) is { } broken)
            {
                return broken;
            }
        }

        if (survey._options.Count == 0)
        {
            return SurveyErrors.NoOptions();
        }

        survey.SelectDistribution(distribution).DistributeVotes(survey._options, numberOfRespondents);
        survey.Raise(new SurveyCreated(survey, createdOn));
        return survey;
    }

    private RuleBrokenError? AddOption(NewSurveyOption option)
    {
        ArgumentNullException.ThrowIfNull(option);

        if (NonEmptyString.Create(option.OptionText, "Option text") is RuleBrokenError noText)
        {
            return noText;
        }

        var trimmed = option.OptionText.Trim();
        if (_options.Any(existing => string.Equals(existing.OptionText.Value.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return SurveyErrors.DuplicateOption();
        }

        var preferred = option.PreferredNumberOfVotes;
        if (preferred < 0)
        {
            return SurveyErrors.NegativePreferredVotes(preferred);
        }

        if (preferred > NumberOfRespondents)
        {
            return SurveyErrors.PreferredVotesExceedRespondents(preferred, NumberOfRespondents);
        }

        var total = _options.Sum(existing => (long)existing.PreferredNumberOfVotes) + preferred;
        if (total > NumberOfRespondents)
        {
            return SurveyErrors.TotalPreferredVotesExceedRespondents(total, NumberOfRespondents);
        }

        _options.Add(new SurveyOption(NonEmptyString.Restore(option.OptionText), preferred));
        return null;
    }

    private IVoteDistribution SelectDistribution(VoteDistribution distribution) => distribution switch
    {
        VoteDistribution.OneSided => new OneSidedVoteDistribution(),
        VoteDistribution.Automatic when IsRigged => new FixedVoteDistribution(),
        VoteDistribution.Automatic => new RandomVoteDistribution(),
        _ => throw new ArgumentOutOfRangeException(nameof(distribution), distribution, null),
    };
}
