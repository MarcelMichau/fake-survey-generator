using FakeSurveyGenerator.Surveys.Domain;
using static FakeSurveyGenerator.Surveys.Tests.SurveyFactory;

namespace FakeSurveyGenerator.Surveys.Tests;

[TestClass]
public sealed class VoteGenerationTests
{
    private const int MaximumRespondents = 1_000_000;

    [TestMethod]
    public void RandomOutcome_MaximumRespondents_AssignsEveryVoteOnce()
    {
        var survey = Created(Create(MaximumRespondents, Option("Tabs"), Option("Spaces")));

        Assert.AreEqual(MaximumRespondents, survey.Options.Sum(option => option.NumberOfVotes));
        Assert.IsFalse(survey.IsRigged);
    }

    [TestMethod]
    public void RandomOutcome_SingleOption_ReceivesEveryVote() =>
        Assert.AreEqual(7, Created(Create(7, Option("Only"))).Options.Single().NumberOfVotes);

    [TestMethod]
    public void RandomOutcome_OneRespondent_CastsOneVote() =>
        Assert.AreEqual(1, Created(Create(1, Option("Tabs"), Option("Spaces"))).Options.Sum(option => option.NumberOfVotes));

    [TestMethod]
    public void FixedOutcome_PreferredVotes_LeavesTheRemainderUnassigned()
    {
        var survey = Created(Create(MaximumRespondents, Option("Tabs", 800_000), Option("Spaces", 100_000), Option("Neither")));

        AssertVotes(survey, 800_000, 100_000, 0);
        Assert.IsTrue(survey.IsRigged);
    }

    [TestMethod]
    public void FixedOutcome_PreferredVotesForOneOptionOnly_LeavesTheOthersAtZero()
    {
        var survey = Created(Create(30, Option("Vim", 20), Option("Emacs")));

        AssertVotes(survey, 20, 0);
    }

    [TestMethod]
    public void OneSidedOutcome_PreferredVotes_PutsEveryVoteOnOneOption()
    {
        var survey = Created(CreateOneSided(MaximumRespondents, Option("Tabs", 800_000), Option("Spaces", 100_000), Option("Neither")));

        Assert.AreEqual(1, survey.Options.Count(option => option.NumberOfVotes > 0));
        Assert.AreEqual(MaximumRespondents, survey.Options.Sum(option => option.NumberOfVotes));
    }

    [TestMethod]
    public void OneSidedOutcome_SingleOptionAndOneRespondent_CastsOneVote() =>
        Assert.AreEqual(1, Created(CreateOneSided(1, Option("Only"))).Options.Single().NumberOfVotes);

    [TestMethod]
    public void OneSidedOutcome_NoOptions_BreaksTheOptionsRule() =>
        Assert.AreEqual("surveys.no-options", Broken(CreateOneSided(10)).Code);
}
