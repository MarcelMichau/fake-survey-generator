namespace FakeSurveyGenerator.SharedKernel;

public interface IDomainEvent
{
    string AuditAction { get; }

    string? AuditReason => null;
}

public interface IAuditable;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property)]
public sealed class NotAuditedAttribute(string justification = "") : Attribute
{
    public string Justification { get; } = justification;
}

public abstract class AggregateRoot : IAuditable
{
    private readonly List<IDomainEvent> _domainEvents = [];

    [NotAudited("Concurrency token, changes on every write.")]
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
