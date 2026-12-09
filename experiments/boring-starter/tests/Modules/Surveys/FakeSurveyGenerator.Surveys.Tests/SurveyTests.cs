using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Domain.Events;
using static FakeSurveyGenerator.Surveys.Tests.SurveyFactory;

namespace FakeSurveyGenerator.Surveys.Tests;

[TestClass]
public sealed class SurveyTests
{
    [TestMethod]
    public void Create_ValidDetail_KeepsTheDetailOwnerAndCreationTime()
    {
        var owner = Owner();

        var survey = Created(Survey.Create(owner, "Tabs or spaces?", "Developers", 10, [Option("Tabs"), Option("Spaces")], Now));

        Assert.AreEqual("Tabs or spaces?", survey.Topic.Value);
        Assert.AreEqual("Developers", survey.RespondentType.Value);
        Assert.AreEqual(10, survey.NumberOfRespondents);
        Assert.AreEqual(owner.Id, survey.OwnerId);
        Assert.AreEqual(Now, survey.CreatedOn);
    }

    [TestMethod]
    public void Create_ValidDetail_RaisesSurveyCreatedForTheSurvey()
    {
        var survey = Created(Create(10, Option("Tabs"), Option("Spaces")));

        var created = (SurveyCreated)survey.DomainEvents.Single();
        Assert.AreSame(survey, created.Survey);
        Assert.AreEqual(Now, created.CreatedOn);
        Assert.AreEqual("surveys.survey.created", created.AuditAction);
    }

    [TestMethod]
    public void Create_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Survey.Create(null!, "Topic", "Type", 1, [Option("A")], Now));
        Assert.ThrowsExactly<ArgumentNullException>(() => Survey.Create(Owner(), "Topic", "Type", 1, null!, Now));
        Assert.ThrowsExactly<ArgumentNullException>(() => Survey.Create(Owner(), "Topic", "Type", 1, [null!], Now));
    }

    [TestMethod]
    [DataRow(null, "Developers", "Survey topic cannot be empty.")]
    [DataRow("  ", "Developers", "Survey topic cannot be empty.")]
    [DataRow("Tabs or spaces?", "", "Respondent type cannot be empty.")]
    public void Create_EmptyText_BreaksTheEmptyTextRule(string? topic, string? respondentType, string detail)
    {
        var broken = Broken(Survey.Create(Owner(), topic, respondentType, 10, [Option("Tabs")], Now));

        Assert.AreEqual("surveys.empty-text", broken.Code);
        Assert.AreEqual(detail, broken.Detail);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void Create_NoRespondents_BreaksTheRespondentRule(int respondents)
    {
        var broken = Broken(Create(respondents, Option("Tabs")));

        Assert.AreEqual("surveys.no-respondents", broken.Code);
        Assert.AreEqual("Survey should have at least one respondent", broken.Detail);
    }

    [TestMethod]
    public void Create_NoOptions_BreaksTheOptionsRule()
    {
        var broken = Broken(Create(10));

        Assert.AreEqual("surveys.no-options", broken.Code);
    }

    [TestMethod]
    public void Create_EmptyOptionText_BreaksTheEmptyTextRule()
    {
        var broken = Broken(Create(10, Option("Tabs"), Option(" ")));

        Assert.AreEqual("surveys.empty-text", broken.Code);
        Assert.AreEqual("Option text cannot be empty.", broken.Detail);
    }

    [TestMethod]
    [DataRow("Tabs", "Tabs")]
    [DataRow("duplicate case insensitive", "DUPLICATE CASE INSENSITIVE")]
    [DataRow("Tabs", "  tabs  ")]
    [DataRow("  Tabs\t", "TABS")]
    public void Create_DuplicateOptionIgnoringCaseAndSurroundingWhitespace_BreaksTheDuplicateRule(string first, string second)
    {
        var broken = Broken(Create(100, Option(first), Option(second)));

        Assert.AreEqual("surveys.duplicate-option", broken.Code);
        Assert.AreEqual("Duplicate survey option.", broken.Detail);
    }

    [TestMethod]
    public void Create_DuplicateOptionWithPreferredVotes_BreaksTheDuplicateRule() =>
        Assert.AreEqual("surveys.duplicate-option", Broken(Create(100, Option("Option with votes"), Option("Option with votes", 50))).Code);

    [TestMethod]
    public void Create_DistinctOptionsDifferingInInnerWhitespace_AreNotDuplicates() =>
        Assert.HasCount(2, Created(Create(10, Option("Tabs or spaces"), Option("Tabs  or spaces"))).Options);

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void Create_NegativePreferredVotes_BreaksTheNegativeRule(int preferred)
    {
        var broken = Broken(Create(100, Option("Tabs", preferred)));

        Assert.AreEqual("surveys.negative-preferred-votes", broken.Code);
        Assert.AreEqual($"Preferred number of votes cannot be negative: {preferred}", broken.Detail);
    }

    [TestMethod]
    [DataRow(150)]
    [DataRow(int.MaxValue)]
    public void Create_PreferredVotesAboveRespondents_BreaksThePreferredRule(int preferred)
    {
        var broken = Broken(Create(100, Option("Tabs", preferred)));

        Assert.AreEqual("surveys.preferred-votes-exceed-respondents", broken.Code);
        Assert.AreEqual($"Preferred number of votes: {preferred} is higher than the number of respondents: 100", broken.Detail);
    }

    [TestMethod]
    public void Create_TotalPreferredVotesAboveRespondents_BreaksTheTotalRule()
    {
        var broken = Broken(Create(100, Option("Tabs", 60), Option("Spaces", 50)));

        Assert.AreEqual("surveys.total-preferred-votes-exceed-respondents", broken.Code);
        Assert.AreEqual("Total preferred number of votes: 110 is higher than the number of respondents: 100", broken.Detail);
    }

    [TestMethod]
    public void Create_PreferredVotesEqualToRespondentsAfterAnotherPreferredOption_BreaksTheTotalRule() =>
        Assert.AreEqual("surveys.total-preferred-votes-exceed-respondents", Broken(Create(100, Option("Tabs", 10), Option("Spaces", 100))).Code);

    [TestMethod]
    public void Create_PreferredVotesSummingToRespondents_IsAccepted()
    {
        var survey = Created(Create(100, Option("Tabs", 60), Option("Spaces", 40)));

        AssertVotes(survey, 60, 40);
    }

    [TestMethod]
    public void Create_Options_KeepInsertionOrderAndText()
    {
        var survey = Created(Create(10, Option("First"), Option("  Second  "), Option(new string('x', 250))));

        Assert.AreEqual("First", survey.Options[0].OptionText.Value);
        Assert.AreEqual("  Second  ", survey.Options[1].OptionText.Value);
        Assert.AreEqual(new string('x', 250), survey.Options[2].OptionText.Value);
    }

    [TestMethod]
    public void Create_ManyOptions_AreAllKept() =>
        Assert.HasCount(100, Created(Create(1_000, [.. Enumerable.Range(1, 100).Select(i => Option($"Option {i}"))])).Options);

    [TestMethod]
    public void IsRigged_NoPreferredVotes_IsFalse() =>
        Assert.IsFalse(Created(Create(10, Option("Tabs"), Option("Spaces", 0))).IsRigged);

    [TestMethod]
    [DataRow(1)]
    [DataRow(5)]
    public void IsRigged_AnyPreferredVotes_IsTrue(int preferred) =>
        Assert.IsTrue(Created(Create(10, Option("Tabs"), Option("Spaces", preferred))).IsRigged);
}
