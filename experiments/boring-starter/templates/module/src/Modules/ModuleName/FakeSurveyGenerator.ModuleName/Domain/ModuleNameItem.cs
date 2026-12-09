using FakeSurveyGenerator.ModuleName.Domain.Events;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.ModuleName.Domain;

internal sealed class ModuleNameItem : AggregateRoot
{
    private ModuleNameItem(ModuleNameItemId id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
    }

    public ModuleNameItemId Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static ModuleNameItem Create(string name, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var item = new ModuleNameItem(ModuleNameItemId.New(), name.Trim(), now);
        item.Raise(new ModuleNameItemCreated(item.Id, now));
        return item;
    }
}
