using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.ModuleName.Domain.Events;

internal sealed record ModuleNameItemCreated(ModuleNameItemId ItemId, DateTimeOffset CreatedAt) : IDomainEvent
{
    public string AuditAction => "modulename.item.created";
}
