using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Surveys.Contracts.IntegrationEvents;
using FakeSurveyGenerator.Surveys.Domain.Events;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys.IntegrationEvents.Publishing;

internal sealed class SurveyCreatedPublisher(SurveysDbContext db, Outbox outbox) : IDomainEventHandler<SurveyCreated>
{
    public Task HandleAsync(SurveyCreated domainEvent, CancellationToken cancellationToken)
    {
        var survey = domainEvent.Survey;
        outbox.Add(db, new SurveyCreatedV1(survey.Id, survey.NumberOfRespondents, survey.Options.Count, domainEvent.CreatedOn));
        return Task.CompletedTask;
    }
}
