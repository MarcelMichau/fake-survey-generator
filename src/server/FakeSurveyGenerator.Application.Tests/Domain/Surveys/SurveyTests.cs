using System.Text.Json;
using AutoFixture;
using AutoFixture.Idioms;
using FakeSurveyGenerator.Application.Domain.Shared;
using FakeSurveyGenerator.Application.Domain.Surveys;
using FakeSurveyGenerator.Application.Domain.Users;
using FakeSurveyGenerator.Application.Tests.Setup;
using Microsoft.EntityFrameworkCore;

namespace FakeSurveyGenerator.Application.Tests.Domain.Surveys;

public sealed class SurveyTests
{
    private readonly Fixture _fixture = new();

    [Test]
    public async Task GivenValidSurveyDetail_WhenCreatingSurvey_ThenValidSurveyIsCreated()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        await Assert.That(survey.Topic.Value).IsEqualTo(topic);
        await Assert.That(survey.NumberOfRespondents).IsEqualTo(numberOfRespondents);
        await Assert.That(survey.RespondentType.Value).IsEqualTo(respondentType);
    }

    [Test]
    public void GivenSomeEmptyFields_WhenCreatingSurvey_ThenExceptionShouldBeThrown()
    {
        var assertion = _fixture.Create<GuardClauseAssertion>();
        assertion.Verify(typeof(Survey).GetConstructors());
    }

    [Test]
    public async Task GivenNoRespondents_WhenCreatingSurvey_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 0;
        var respondentType = _fixture.Create<NonEmptyString>();

        await Assert
            .That(() => { _ = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType); })
            .ThrowsException().And.IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task GivenValidOption_WhenAddingOptionToSurvey_ShouldAddOptionToSurveyOptionsList()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var option1 = _fixture.Create<NonEmptyString>();
        var option2 = _fixture.Create<NonEmptyString>();

        survey.AddSurveyOption(option1);
        survey.AddSurveyOption(option2);

        await Assert.That(survey.Options.Count).IsEqualTo(2);
        await Assert.That(survey.Options[0].OptionText.Value).IsEqualTo(option1);
        await Assert.That(survey.Options[^1].OptionText.Value).IsEqualTo(option2);
    }

    [Test]
    public async Task GivenEmptyOption_WhenAddingOptionToSurvey_ThenExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        await Assert.That(() =>
        {
            var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

            survey.AddSurveyOption(NonEmptyString.Create(""));
        }).ThrowsException();
    }

    [Test]
    public async Task GivenDuplicateOption_WhenAddingOptionToSurvey_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var optionText = NonEmptyString.Create("Duplicate Option");

        survey.AddSurveyOption(optionText);

        await Assert.That(() => { survey.AddSurveyOption(optionText); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>().And.HasMessageEqualTo("Duplicate survey option.");
    }

    [Test]
    public async Task
        GivenDuplicateOptionWithDifferentCase_WhenAddingOptionToSurvey_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(NonEmptyString.Create("duplicate case insensitive"));

        await Assert.That(() => { survey.AddSurveyOption(NonEmptyString.Create("DUPLICATE CASE INSENSITIVE")); })
            .ThrowsException().And.IsTypeOf<SurveyDomainException>().And.HasMessageEqualTo("Duplicate survey option.");
    }

    [Test]
    public async Task
        GivenDuplicateOptionWithPreferredVotes_WhenAddingOptionToSurvey_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var optionText = NonEmptyString.Create("Option with votes");
        survey.AddSurveyOption(optionText);

        await Assert.That(() => { survey.AddSurveyOption(optionText, 50); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>().And.HasMessageEqualTo("Duplicate survey option.");
    }

    [Test]
    public async Task GivenNullOptionCollection_WhenAddingSurveyOptions_ThenArgumentNullExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        await Assert.That(() => { survey.AddSurveyOptions(null!); }).ThrowsException().And
            .IsTypeOf<ArgumentNullException>();
    }

    [Test]
    public async Task GivenEmptyOptionCollection_WhenAddingSurveyOptions_ThenNoOptionsShouldBeAdded()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOptions([]);

        await Assert.That(survey.Options.Count).IsEqualTo(0);
    }

    [Test]
    public async Task GivenValidOptionCollection_WhenAddingSurveyOptions_ThenAllOptionsShouldBeAdded()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 30),
            new(NonEmptyString.Create("Option 2"), 20),
            new(NonEmptyString.Create("Option 3"), 50)
        };

        survey.AddSurveyOptions(options);

        await Assert.That(survey.Options.Count).IsEqualTo(3);
        await Assert.That(survey.Options.Sum(o => o.PreferredNumberOfVotes)).IsEqualTo(100);
    }

    [Test]
    public async Task GivenSurveyWithNoOption_WhenCalculatingOutcome_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        await Assert.That(() =>
        {
            var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

            survey.CalculateOutcome();
        }).ThrowsException().And.IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task GivenSurveyWithOptions_WhenCalculatingOutcome_ThenOptionNumberOfVotesShouldBeDistributedEvenly()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());

        survey.CalculateOutcome();

        await Assert.That(survey.Options.Sum(option => option.NumberOfVotes)).IsEqualTo(numberOfRespondents);
    }

    [Test]
    public async Task GivenSurveyWithOptions_WhenCalculatingOneSidedOutcome_ThenOneOptionShouldReceiveAllVotes()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());

        survey.CalculateOneSidedOutcome();

        await Assert.That(survey.Options.Max(option => option.NumberOfVotes)).IsEqualTo(numberOfRespondents);
    }

    [Test]
    public async Task
        GivenSurveyWithOptionsHavingPreferredNumberOfVotes_WhenCalculatingOutcome_ThenEachOptionShouldHaveExpectedPreferredNumberOfVotes()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 1000;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 600);
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 400);

        survey.CalculateOutcome();

        await Assert.That(survey.Options[0].NumberOfVotes).IsEqualTo(600);
        await Assert.That(survey.Options[^1].NumberOfVotes).IsEqualTo(400);

        await Assert.That(survey.IsRigged).IsTrue();
    }

    [Test]
    public async Task
        GivenSurveyWithOneOptionHavingPreferredNumberOfVotesExceedingTotalRespondents_WhenAddingOptionToSurvey_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), numberOfRespondents - 1);

        await Assert.That(() => { survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), numberOfRespondents + 1); })
            .ThrowsException().And.IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task
        GivenSurveyWithOptionsWhereCombinedPreferredNumberOfVotesExceedTotalRespondents_WhenAddingOptionToSurvey_ThenSurveyDomainExceptionShouldBeThrown()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), numberOfRespondents);

        await Assert.That(() => { survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), numberOfRespondents + 1); })
            .ThrowsException().And.IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task
        GivenValidSurveyDetail_WhenCreatingSurvey_ThenValidSurveyIsCreatedWithSurveyCreatedEventAddedToDomainEvents()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());

        foreach (var surveyDomainEvent in survey.DomainEvents)
        {
            await Assert.That(surveyDomainEvent).IsTypeOf<SurveyCreatedDomainEvent>();
        }

        var surveyCreatedEvent = (SurveyCreatedDomainEvent)survey.DomainEvents.First();

        await Assert.That(surveyCreatedEvent.Survey).IsEqualTo(survey);
    }

    [Test]
    public async Task IsRigged_NoOptions_ReturnsFalse()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            1000,
            fixture.Create<NonEmptyString>());

        var isRigged = survey.IsRigged;

        await Assert.That(isRigged).IsFalse();
    }

    [Test]
    public async Task IsRigged_OnlyNonRiggedOptions_ReturnsFalse()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            1000,
            fixture.Create<NonEmptyString>());

        survey.AddSurveyOption(fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());

        var isRigged = survey.IsRigged;

        await Assert.That(isRigged).IsFalse();
    }

    [Test]
    public async Task IsRigged_OneRiggedOption_ReturnsTrue()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            1000,
            fixture.Create<NonEmptyString>());

        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), 100);

        var isRigged = survey.IsRigged;

        await Assert.That(isRigged).IsTrue();
    }

    [Test]
    public async Task IsRigged_MultipleRiggedOptions_ReturnsTrue()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            1000,
            fixture.Create<NonEmptyString>());

        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), 200);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), 300);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), 400);

        var isRigged = survey.IsRigged;

        await Assert.That(isRigged).IsTrue();
    }

    [Test]
    public async Task IsRigged_MixedRiggedAndNonRiggedOptions_ReturnsTrue()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            1000,
            fixture.Create<NonEmptyString>());

        survey.AddSurveyOption(fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), 250);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());

        var isRigged = survey.IsRigged;

        await Assert.That(isRigged).IsTrue();
    }

    [Test]
    public async Task IsRigged_OptionWithMinimumPreferredVotes_ReturnsTrue()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            1000,
            fixture.Create<NonEmptyString>());

        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), 1);

        var isRigged = survey.IsRigged;

        await Assert.That(isRigged).IsTrue();
    }

    [Test]
    public async Task AddSurveyOption_VeryLongOptionText_AddsOptionSuccessfully()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            fixture.Create<int>(),
            fixture.Create<NonEmptyString>());

        var longText = new string('A', 10000);
        var option = NonEmptyString.Create(longText);

        survey.AddSurveyOption(option);

        await Assert.That(survey.Options).Count().IsEqualTo(1);
        await Assert.That(survey.Options[0].OptionText.Value).IsEqualTo(longText);
    }

    [Test]
    public async Task AddSurveyOption_MultipleOptionsAdded_MaintainsInsertionOrder()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            fixture.Create<int>(),
            fixture.Create<NonEmptyString>());

        var option1 = NonEmptyString.Create("First Option");
        var option2 = NonEmptyString.Create("Second Option");
        var option3 = NonEmptyString.Create("Third Option");

        survey.AddSurveyOption(option1);
        survey.AddSurveyOption(option2);
        survey.AddSurveyOption(option3);

        await Assert.That(survey.Options).Count().IsEqualTo(3);
        await Assert.That(survey.Options[0].OptionText.Value).IsEqualTo("First Option");
        await Assert.That(survey.Options[1].OptionText.Value).IsEqualTo("Second Option");
        await Assert.That(survey.Options[2].OptionText.Value).IsEqualTo("Third Option");
    }

    [Test]
    public async Task AddSurveyOption_AddingToNonEmptyList_AppendsOptionCorrectly()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            fixture.Create<int>(),
            fixture.Create<NonEmptyString>());

        var existingOption = NonEmptyString.Create("Existing Option");
        survey.AddSurveyOption(existingOption);

        var newOption = NonEmptyString.Create("New Option");

        survey.AddSurveyOption(newOption);

        await Assert.That(survey.Options).Count().IsEqualTo(2);
        await Assert.That(survey.Options[0].OptionText.Value).IsEqualTo("Existing Option");
        await Assert.That(survey.Options[1].OptionText.Value).IsEqualTo("New Option");
    }

    [Test]
    public async Task AddSurveyOption_OptionTextWithLeadingTrailingSpaces_AddsOptionSuccessfully()
    {
        var fixture = new Fixture();
        var survey = new Survey(
            fixture.Create<User>(),
            fixture.Create<NonEmptyString>(),
            fixture.Create<int>(),
            fixture.Create<NonEmptyString>());

        var option1 = NonEmptyString.Create(" Option ");
        var option2 = NonEmptyString.Create("  Option  ");

        survey.AddSurveyOption(option1);

        await Assert.That(survey.Options).Count().IsEqualTo(1);
        await Assert.That(survey.Options[0].OptionText.Value).IsEqualTo(" Option ");

        await Assert.That(() => { survey.AddSurveyOption(option2); }).ThrowsException()
            .And.IsTypeOf<SurveyDomainException>()
            .And.HasMessageEqualTo("Duplicate survey option.");
    }

    [Test]
    public async Task CalculateOneSidedOutcome_NoOptions_ThrowsSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        await Assert.That(survey.CalculateOneSidedOutcome)
            .ThrowsExactly<SurveyDomainException>();
    }

    [Test]
    public async Task CalculateOneSidedOutcome_SingleOption_AllVotesToSingleOption()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());

        survey.CalculateOneSidedOutcome();

        await Assert.That(survey.Options.Count).IsEqualTo(1);
        await Assert.That(survey.Options[0].NumberOfVotes).IsEqualTo(numberOfRespondents);
    }

    [Test]
    public async Task CalculateOneSidedOutcome_MinimumRespondents_DistributesOneVoteToSingleOption()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 1;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());

        survey.CalculateOneSidedOutcome();

        var totalVotes = survey.Options.Sum(option => option.NumberOfVotes);
        var optionsWithVotes = survey.Options.Count(option => option.NumberOfVotes > 0);

        await Assert.That(totalVotes).IsEqualTo(1);
        await Assert.That(optionsWithVotes).IsEqualTo(1);
        await Assert.That(survey.Options.Max(option => option.NumberOfVotes)).IsEqualTo(1);
    }

    [Test]
    public async Task CalculateOneSidedOutcome_MultipleOptions_OnlyOneOptionReceivesAllVotes()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>());

        survey.CalculateOneSidedOutcome();

        var totalVotes = survey.Options.Sum(option => option.NumberOfVotes);
        var maxVotes = survey.Options.Max(option => option.NumberOfVotes);
        var optionsWithVotes = survey.Options.Count(option => option.NumberOfVotes > 0);
        var optionsWithoutVotes = survey.Options.Count(option => option.NumberOfVotes == 0);

        await Assert.That(totalVotes).IsEqualTo(numberOfRespondents);
        await Assert.That(maxVotes).IsEqualTo(numberOfRespondents);
        await Assert.That(optionsWithVotes).IsEqualTo(1);
        await Assert.That(optionsWithoutVotes).IsEqualTo(survey.Options.Count - 1);
    }

    [Test]
    public async Task AddSurveyOptions_SingleOptionInCollection_ShouldAddOneOption()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Single Option"), 50)
        };

        survey.AddSurveyOptions(options);

        await Assert.That(survey.Options.Count).IsEqualTo(1);
        await Assert.That(survey.Options[0].OptionText.Value).IsEqualTo("Single Option");
        await Assert.That(survey.Options[0].PreferredNumberOfVotes).IsEqualTo(50);
    }

    [Test]
    public async Task AddSurveyOptions_CollectionWithDuplicateOptions_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 30),
            new(NonEmptyString.Create("Option 1"), 20)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOptions_OptionWithPreferredVotesExceedingRespondents_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 150)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task
        AddSurveyOptions_CollectionWithCombinedVotesExceedingRespondents_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 60),
            new(NonEmptyString.Create("Option 2"), 50)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOptions_OptionsWithZeroPreferredVotes_ShouldAddOptionsSuccessfully()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 0),
            new(NonEmptyString.Create("Option 2"), 0)
        };

        survey.AddSurveyOptions(options);

        await Assert.That(survey.Options.Count).IsEqualTo(2);
        await Assert.That(survey.Options[0].PreferredNumberOfVotes).IsEqualTo(0);
        await Assert.That(survey.Options[1].PreferredNumberOfVotes).IsEqualTo(0);
    }

    [Test]
    public async Task AddSurveyOptions_OptionsWithNegativePreferredVotes_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), -10),
            new(NonEmptyString.Create("Option 2"), -5)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOptions_CollectionWithPreferredVotesEqualingRespondents_ShouldAddOptionsSuccessfully()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 1000;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 400),
            new(NonEmptyString.Create("Option 2"), 300),
            new(NonEmptyString.Create("Option 3"), 300)
        };

        survey.AddSurveyOptions(options);

        await Assert.That(survey.Options.Count).IsEqualTo(3);
        await Assert.That(survey.Options.Sum(o => o.PreferredNumberOfVotes)).IsEqualTo(1000);
    }

    [Test]
    public async Task AddSurveyOptions_OptionWithMinIntPreferredVotes_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), int.MinValue)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOptions_LargeCollectionOfOptions_ShouldAddAllOptions()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 10000;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>();
        for (var i = 0; i < 100; i++)
        {
            options.Add(new SurveyOption(NonEmptyString.Create($"Option {i}"), 0));
        }

        survey.AddSurveyOptions(options);

        await Assert.That(survey.Options.Count).IsEqualTo(100);
    }

    [Test]
    public async Task AddSurveyOptions_ExceptionOnSecondOption_ShouldThrowAndFirstOptionShouldBeAdded()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), 50),
            new(NonEmptyString.Create("Option 1"), 30)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();

        await Assert.That(survey.Options.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AddSurveyOptions_CollectionWithCaseInsensitiveDuplicates_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("option 1"), 30),
            new(NonEmptyString.Create("OPTION 1"), 20)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOptions_OptionWithMaxIntPreferredVotes_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();

        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var options = new List<SurveyOption>
        {
            new(NonEmptyString.Create("Option 1"), int.MaxValue)
        };

        await Assert.That(() => { survey.AddSurveyOptions(options); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task ToString_ValidSurveyWithOptions_ReturnsJsonContainingAllProperties()
    {
        var topic = _fixture.Create<NonEmptyString>();
        var numberOfRespondents = _fixture.Create<int>();
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        var option1 = _fixture.Create<NonEmptyString>();
        var option2 = _fixture.Create<NonEmptyString>();
        survey.AddSurveyOption(option1);
        survey.AddSurveyOption(option2);

        var result = survey.ToString();

        await Assert.That(result).IsNotNull();
        await Assert.That(result).IsNotEmpty();

        using var doc = JsonSerializer.Deserialize<JsonDocument>(result);
        await Assert.That(doc).IsNotNull();
        await Assert.That(doc!.RootElement.TryGetProperty("Topic", out _)).IsTrue();
        await Assert.That(doc.RootElement.TryGetProperty("NumberOfRespondents", out _)).IsTrue();
        await Assert.That(doc.RootElement.TryGetProperty("RespondentType", out _)).IsTrue();
        await Assert.That(doc.RootElement.TryGetProperty("Options", out _)).IsTrue();
    }

    [Test]
    public async Task CalculateOutcome_WithSingleOption_DistributesAllVotesToSingleOption()
    {
        var fixture = new Fixture();
        var topic = fixture.Create<NonEmptyString>();
        var numberOfRespondents = fixture.Create<int>();
        var respondentType = fixture.Create<NonEmptyString>();

        var survey = new Survey(fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());

        survey.CalculateOutcome();

        await Assert.That(survey.Options).Count().IsEqualTo(1);
        await Assert.That(survey.Options[0].NumberOfVotes).IsEqualTo(numberOfRespondents);
    }

    [Test]
    public async Task CalculateOutcome_WithOneRespondent_DistributesOneVoteCorrectly()
    {
        var fixture = new Fixture();
        var topic = fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 1;
        var respondentType = fixture.Create<NonEmptyString>();

        var survey = new Survey(fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());

        survey.CalculateOutcome();

        await Assert.That(survey.Options.Sum(option => option.NumberOfVotes)).IsEqualTo(1);
        await Assert.That(survey.Options.Any(option => option.NumberOfVotes == 1)).IsTrue();
    }

    [Test]
    public async Task CalculateOutcome_CalledMultipleTimes_RedistributesVotesCorrectly()
    {
        var fixture = new Fixture();
        var topic = fixture.Create<NonEmptyString>();
        var numberOfRespondents = fixture.Create<int>();
        var respondentType = fixture.Create<NonEmptyString>();

        var survey = new Survey(fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());

        survey.CalculateOutcome();
        var firstCalculationVotes = survey.Options.Sum(option => option.NumberOfVotes);

        survey.CalculateOutcome();
        var secondCalculationVotes = survey.Options.Sum(option => option.NumberOfVotes);

        await Assert.That(firstCalculationVotes).IsEqualTo(numberOfRespondents);
        await Assert.That(secondCalculationVotes).IsEqualTo(numberOfRespondents);
    }

    [Test]
    public async Task CalculateOutcome_WithSingleOptionAndPreferredVotes_DistributesPreferredVotesToSingleOption()
    {
        var fixture = new Fixture();
        var topic = fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        const int preferredVotes = 100;
        var respondentType = fixture.Create<NonEmptyString>();

        var survey = new Survey(fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>(), preferredVotes);

        survey.CalculateOutcome();

        await Assert.That(survey.Options).Count().IsEqualTo(1);
        await Assert.That(survey.Options[0].NumberOfVotes).IsEqualTo(preferredVotes);
        await Assert.That(survey.IsRigged).IsTrue();
    }

    [Test]
    public async Task CalculateOutcome_WithMinimumRespondentsAndSingleOption_DistributesSingleVote()
    {
        var fixture = new Fixture();
        var topic = fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 1;
        var respondentType = fixture.Create<NonEmptyString>();

        var survey = new Survey(fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(fixture.Create<NonEmptyString>());

        survey.CalculateOutcome();

        await Assert.That(survey.Options[0].NumberOfVotes).IsEqualTo(1);
    }

    [Test]
    public async Task AddSurveyOption_WithZeroPreferredVotes_ShouldAddOptionSuccessfully()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        var optionText = _fixture.Create<NonEmptyString>();

        survey.AddSurveyOption(optionText, 0);

        await Assert.That(survey.Options).Count().IsEqualTo(1);
        await Assert.That(survey.Options[0].PreferredNumberOfVotes).IsEqualTo(0);
    }

    [Test]
    public async Task AddSurveyOption_WithNegativePreferredVotes_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        var optionText = _fixture.Create<NonEmptyString>();

        await Assert.That(() => { survey.AddSurveyOption(optionText, -10); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOption_WithIntMinValuePreferredVotes_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        var optionText = _fixture.Create<NonEmptyString>();

        await Assert.That(() => { survey.AddSurveyOption(optionText, int.MinValue); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOption_WithIntMaxValuePreferredVotes_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        var optionText = _fixture.Create<NonEmptyString>();

        await Assert.That(() => { survey.AddSurveyOption(optionText, int.MaxValue); }).ThrowsException().And
            .IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task AddSurveyOption_WithSumOfPreferredVotesEqualToNumberOfRespondents_ShouldAddOptionsSuccessfully()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 1000;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);

        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 400);
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 300);
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 300);

        await Assert.That(survey.Options).Count().IsEqualTo(3);
        await Assert.That(survey.Options.Sum(o => o.PreferredNumberOfVotes)).IsEqualTo(1000);
    }

    [Test]
    public async Task
        AddSurveyOption_WithPreferredVotesEqualToNumberOfRespondentsWhenOptionsExist_ShouldThrowSurveyDomainException()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 10);

        await Assert.That(() => { survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), numberOfRespondents); })
            .ThrowsException().And.IsTypeOf<SurveyDomainException>();
    }

    [Test]
    public async Task
        AddSurveyOption_WithPreferredVotesEqualToNumberOfRespondentsWhenNoOptionsExist_ShouldAddOptionSuccessfully()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        var optionText = _fixture.Create<NonEmptyString>();

        survey.AddSurveyOption(optionText, numberOfRespondents);

        await Assert.That(survey.Options).Count().IsEqualTo(1);
        await Assert.That(survey.Options[0].PreferredNumberOfVotes).IsEqualTo(numberOfRespondents);
    }

    [Test]
    public async Task
        AddSurveyOption_WithPreferredVotesExceedingNumberOfRespondents_ShouldThrowSurveyDomainExceptionWithCorrectMessage()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        var optionText = _fixture.Create<NonEmptyString>();
        const int preferredVotes = 150;

        await Assert.That(() => { survey.AddSurveyOption(optionText, preferredVotes); }).ThrowsException()
            .And.IsTypeOf<SurveyDomainException>()
            .And.HasMessageEqualTo(
                $"Preferred number of votes: {preferredVotes} is higher than the number of respondents: {numberOfRespondents}");
    }

    [Test]
    public async Task
        AddSurveyOption_WithSumOfPreferredVotesExceedingNumberOfRespondents_ShouldThrowSurveyDomainExceptionWithCorrectMessage()
    {
        var topic = _fixture.Create<NonEmptyString>();
        const int numberOfRespondents = 100;
        var respondentType = _fixture.Create<NonEmptyString>();
        var survey = new Survey(_fixture.Create<User>(), topic, numberOfRespondents, respondentType);
        survey.AddSurveyOption(_fixture.Create<NonEmptyString>(), 60);
        var optionText = _fixture.Create<NonEmptyString>();
        const int preferredVotes = 50;

        await Assert.That(() => { survey.AddSurveyOption(optionText, preferredVotes); }).ThrowsException()
            .And.IsTypeOf<SurveyDomainException>()
            .And.HasMessageEqualTo(
                $"Total preferred number of votes: {60 + preferredVotes} is higher than the number of respondents: {numberOfRespondents}");
    }

    [Test]
    public async Task ToString_SurveyLoadedWithItsOwner_DoesNotThrowOnObjectCycle()
    {
        using var context = SurveyContextFactory.Create();
        await SurveyContextFactory.SeedSampleData(context);
        var survey = await context.Surveys.Include(s => s.Owner).ThenInclude(o => o.OwnedSurveys).FirstAsync();

        var result = survey.ToString();

        using var doc = JsonSerializer.Deserialize<JsonDocument>(result);
        await Assert.That(doc!.RootElement.GetProperty("Topic").GetString()).IsEqualTo(survey.Topic.Value);
    }
}
