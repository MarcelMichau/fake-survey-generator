using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Modularity.Persistence;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "Domain-event handler, not a .NET event handler delegate.")]
public interface IDomainEventHandler<in TEvent> : IDomainEventHandler where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);

    Task IDomainEventHandler.HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        HandleAsync((TEvent)domainEvent, cancellationToken);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "Domain-event handler, not a .NET event handler delegate.")]
public interface IDomainEventHandler
{
    Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken);
}

public static class DomainEventRegistration
{
    public static IServiceCollection AddDomainEventHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : IDomainEvent
        where THandler : class, IDomainEventHandler<TEvent> =>
        services.AddKeyedScoped<IDomainEventHandler, THandler>(typeof(TEvent));
}

internal sealed class DomainEventsAndAuditInterceptor(IServiceProvider services, ICurrentActor actor, TimeProvider clock) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        throw new NotSupportedException("Module DbContexts save with SaveChangesAsync, so domain event handlers can run asynchronously.");

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var db = eventData.Context!;

        var raised = await DispatchDomainEventsAsync(db, cancellationToken);
        WriteAuditEntries(db, raised);
        return result;
    }

    private async Task<Dictionary<object, List<IDomainEvent>>> DispatchDomainEventsAsync(DbContext db, CancellationToken cancellationToken)
    {
        var raised = new Dictionary<object, List<IDomainEvent>>(ReferenceEqualityComparer.Instance);
        while (true)
        {
            var pending = db.ChangeTracker.Entries<AggregateRoot>()
                .Select(entry => entry.Entity)
                .Where(aggregate => aggregate.DomainEvents.Count > 0)
                .ToList();
            if (pending.Count == 0)
            {
                return raised;
            }

            foreach (var aggregate in pending)
            {
                var events = aggregate.DomainEvents.ToList();
                aggregate.ClearDomainEvents();
                if (!raised.TryGetValue(aggregate, out var list))
                {
                    raised[aggregate] = list = [];
                }

                list.AddRange(events);
                foreach (var domainEvent in events)
                {
                    foreach (var handler in services.GetKeyedServices<IDomainEventHandler>(domainEvent.GetType()))
                    {
                        await handler.HandleAsync(domainEvent, cancellationToken);
                    }
                }
            }
        }
    }

    private void WriteAuditEntries(DbContext db, Dictionary<object, List<IDomainEvent>> raised)
    {
        var schema = db.Model.GetDefaultSchema() ?? "dbo";
        Actor? current = null;
        var now = clock.GetUtcNow();
        var traceId = Activity.Current?.TraceId.ToHexString();

        var entries = new List<AuditEntry>();
        foreach (var entry in db.ChangeTracker.Entries().Where(IsAuditedRoot).ToList())
        {
            var changes = Changes(db, entry);
            if (entry.State == EntityState.Unchanged && changes.Count == 0)
            {
                continue;
            }

            var entityType = entry.Metadata.ClrType.Name;
            var entityId = string.Join(",", entry.Metadata.FindPrimaryKey()!.Properties.Select(key => ProviderValue(entry.Property(key.Name))));
            var actions = raised.TryGetValue(entry.Entity, out var events) && events.Count > 0
                ? events.Select(e => (e.AuditAction, e.AuditReason))
                : [($"{schema}.{entityType.ToLowerInvariant()}.{Verb(entry.State)}", null)];

            var by = current ??= actor.Actor;
            entries.AddRange(actions.Select(action => new AuditEntry
            {
                Id = Guid.CreateVersion7(now),
                OccurredAt = now,
                Action = action.AuditAction,
                EntityType = entityType,
                EntityId = entityId,
                ActorId = by.Id,
                ActorType = by.Type.ToString().ToLowerInvariant(),
                ClientAppId = by.ClientAppId,
                OnBehalfOfId = by.OnBehalfOfId,
                Changes = changes.ToJsonString(),
                Reason = action.AuditReason,
                TraceId = traceId,
            }));
        }

        db.Set<AuditEntry>().AddRange(entries);
    }

    private static bool IsAuditedRoot(EntityEntry entry) =>
        entry.Entity is IAuditable
        && !entry.Metadata.IsOwned()
        && entry.Metadata.IsAudited();

    private static JsonArray Changes(DbContext db, EntityEntry entry, string prefix = "")
    {
        var changes = new JsonArray();
        if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
        {
            foreach (var property in entry.Properties)
            {
                var treatment = property.Metadata.GetAuditTreatment();
                if (treatment == AuditTreatment.Excluded || (entry.State == EntityState.Modified && !property.IsModified))
                {
                    continue;
                }

                var name = prefix + property.Metadata.Name;
                if (treatment == AuditTreatment.ChangedOnly)
                {
                    changes.Add((JsonNode)new JsonObject { ["property"] = name, ["changed"] = true });
                    continue;
                }

                var from = entry.State == EntityState.Added ? null : ProviderValue(property, original: true);
                var to = entry.State == EntityState.Deleted ? null : ProviderValue(property);
                changes.Add((JsonNode)new JsonObject { ["property"] = name, ["from"] = ToJson(from), ["to"] = ToJson(to) });
            }
        }

        foreach (var navigation in entry.Navigations.Where(n => n.Metadata.TargetEntityType.IsOwned()))
        {
            var owned = navigation.CurrentValue switch
            {
                System.Collections.IEnumerable items and not string => items.Cast<object>(),
                { } single => [single],
                null => [],
            };

            foreach (var child in owned)
            {
                foreach (var change in Changes(db, db.Entry(child), $"{prefix}{navigation.Metadata.Name}."))
                {
                    changes.Add(change!.DeepClone());
                }
            }
        }

        return changes;
    }

    private static object? ProviderValue(PropertyEntry property, bool original = false)
    {
        var value = original ? property.OriginalValue : property.CurrentValue;
        var converter = property.Metadata.GetValueConverter() ?? property.Metadata.FindTypeMapping()?.Converter;
        return value is null || converter is null ? value : converter.ConvertToProvider(value);
    }

    private static JsonNode? ToJson(object? value) => value switch
    {
        null => null,
        _ when AuditValueJsonContext.Default.GetTypeInfo(value.GetType()) is { } typeInfo => JsonSerializer.SerializeToNode(value, typeInfo),
        _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    private static string Verb(EntityState state) => state switch
    {
        EntityState.Added => "created",
        EntityState.Deleted => "deleted",
        _ => "modified",
    };
}

[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(char))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(DateOnly))]
[JsonSerializable(typeof(TimeOnly))]
[JsonSerializable(typeof(TimeSpan))]
[JsonSerializable(typeof(byte[]))]
internal sealed partial class AuditValueJsonContext : JsonSerializerContext;
