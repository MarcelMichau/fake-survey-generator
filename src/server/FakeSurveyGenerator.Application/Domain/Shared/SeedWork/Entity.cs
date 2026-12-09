using System.Runtime.CompilerServices;
using FakeSurveyGenerator.Application.DomainEvents;

namespace FakeSurveyGenerator.Application.Domain.Shared.SeedWork;

public abstract class Entity<TId> : IEquatable<Entity<TId>>
{
    private readonly Lazy<int> _requestedHashCode;
    private readonly List<IDomainEvent> _domainEvents = [];

    public virtual TId Id { get; protected init; } = default!;

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected Entity()
    {
        _requestedHashCode = new Lazy<int>(() =>
                Id is null ? 31 : HashCode.Combine(Id),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public void AddDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    public void RemoveDomainEvent(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Remove(domainEvent);
    }

    public void ClearDomainEvents()
    {
        _domainEvents.Clear();
    }

    protected virtual bool IsTransient()
    {
        return Id is null || Id.Equals(default(TId));
    }

    public override bool Equals(object? obj)
    {
        if (obj is Entity<TId> entity)
        {
            return Equals(entity);
        }

        return false;
    }

    public virtual bool Equals(Entity<TId>? other)
    {
        if (other is null)
            return false;

        if (ReferenceEquals(this, other))
            return true;

        if (GetType() != other.GetType())
            return false;

        if (IsTransient() || other.IsTransient())
            return false;

        return EqualityComparer<TId>.Default.Equals(Id, other.Id);
    }

    public override int GetHashCode()
    {
        return IsTransient() ? HashCode.Combine(GetType().Name, RuntimeHelpers.GetHashCode(this)) : _requestedHashCode.Value;
    }

    public static bool operator ==(Entity<TId>? left, Entity<TId>? right)
    {
        if (ReferenceEquals(left, null) && ReferenceEquals(right, null))
            return true;

        if (ReferenceEquals(left, null) || ReferenceEquals(right, null))
            return false;

        return left.Equals(right);
    }

    public static bool operator !=(Entity<TId>? left, Entity<TId>? right)
    {
        return !(left == right);
    }
}

public abstract class Entity : Entity<int>;
