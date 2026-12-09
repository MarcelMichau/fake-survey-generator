using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Surveys.Domain.Events;

internal sealed record SurveyCreated(Survey Survey, DateTimeOffset CreatedOn) : IDomainEvent
{
    public string AuditAction => "surveys.survey.created";
}
