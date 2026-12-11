using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Messaging;

public sealed class IntegrationEventRegistry
{
    private readonly Dictionary<Type, JsonTypeInfo> _jsonByType = [];
    private readonly Dictionary<string, JsonTypeInfo> _jsonBySubject = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Module, string Subject), HandlerRegistration> _handlers = [];

    public IntegrationEventRegistry(IReadOnlyList<MessagingDescription> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        Modules = modules;
        var topics = new HashSet<string>(StringComparer.Ordinal);
        var publisherBySubject = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var module in modules)
        {
            if (!topics.Add(module.Topic))
            {
                throw new InvalidOperationException($"Multiple modules declare topic '{module.Topic}'.");
            }

            foreach (var publication in module.Publications)
            {
                if (publisherBySubject.TryGetValue(publication.Subject, out var publisher))
                {
                    throw new InvalidOperationException(
                        $"Module '{module.Topic}' declares subject '{publication.Subject}', already declared by '{publisher}'.");
                }

                publisherBySubject.Add(publication.Subject, module.Topic);
                _jsonByType.Add(publication.Json.Type, publication.Json);
                _jsonBySubject.Add(publication.Subject, publication.Json);
            }
        }

        var subscriptions = new HashSet<(string Topic, string Name)>();
        foreach (var module in modules)
        {
            foreach (var subscription in module.Subscriptions)
            {
                if (!topics.Contains(subscription.Topic) || !subscriptions.Add((subscription.Topic, subscription.Name)))
                {
                    throw new InvalidOperationException(
                        $"Module '{module.Topic}' declares subscription '{subscription.Topic}/{subscription.Name}' on an unknown topic or with a duplicate name.");
                }

                if (subscription.Consumers.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"Module '{module.Topic}' declares subscription '{subscription.Topic}/{subscription.Name}' without a handler.");
                }

                foreach (var consumer in subscription.Consumers)
                {
                    if (!publisherBySubject.TryGetValue(consumer.Subject, out var publisher) || publisher != subscription.Topic
                        || _jsonBySubject[consumer.Subject].Type != consumer.EventType)
                    {
                        throw new InvalidOperationException(
                            $"Module '{module.Topic}' consumes '{consumer.Subject}' as '{consumer.EventType.Name}', which is not declared on topic '{subscription.Topic}'.");
                    }

                    AddHandler(module.Topic, consumer);
                }
            }
        }
    }

    public IReadOnlyList<MessagingDescription> Modules { get; }

    private void AddHandler(string module, IntegrationEventConsumer consumer)
    {
        var registration = new HandlerRegistration(consumer.EventType, $"{module}.{consumer.Subject}", consumer.DbContextType, consumer.Invoke);
        if (!_handlers.TryAdd((module, consumer.Subject), registration))
        {
            throw new InvalidOperationException(
                $"Module '{module}' already has a handler for '{consumer.Subject}'. Declare one handler per subject and module.");
        }
    }

    internal JsonTypeInfo<TEvent> JsonFor<TEvent>() where TEvent : IIntegrationEvent =>
        _jsonByType.TryGetValue(typeof(TEvent), out var info)
            ? (JsonTypeInfo<TEvent>)info
            : throw new InvalidOperationException($"Integration event {typeof(TEvent).Name} is not declared by its publishing module.");

    internal JsonTypeInfo? JsonFor(string subject) => _jsonBySubject.GetValueOrDefault(subject);

    internal HandlerRegistration? HandlerFor(string module, string subject) => _handlers.GetValueOrDefault((module, subject));
}

internal sealed record HandlerRegistration(
    Type EventType,
    string HandlerName,
    Type DbContextType,
    Func<IServiceProvider, object, CancellationToken, Task<HandleResult>> Invoke);

public sealed class Outbox(IntegrationEventRegistry registry, ICurrentActor actor, TimeProvider clock)
{
    public async Task AddAsync<TEvent>(DbContext db, TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var orderingKey = integrationEvent.OrderingKey;
        if (string.IsNullOrEmpty(orderingKey) || orderingKey.Length > OutboxMessage.MaxOrderingKeyLength)
        {
            throw new ArgumentException(
                $"{TEvent.Subject}: the ordering key must be 1 to {OutboxMessage.MaxOrderingKeyLength} characters (Service Bus SessionId); it is {orderingKey?.Length ?? 0}.",
                nameof(integrationEvent));
        }

        var payload = JsonSerializer.Serialize(integrationEvent, registry.JsonFor<TEvent>());
        var payloadBytes = Encoding.UTF8.GetByteCount(payload);
        if (payloadBytes > OutboxMessage.MaxPayloadBytes)
        {
            throw new ArgumentException(
                $"{TEvent.Subject}: the payload is {payloadBytes} bytes; the limit is {OutboxMessage.MaxPayloadBytes}. Publish a reference to the data instead.",
                nameof(integrationEvent));
        }

        var sequenceNumber = await NextSequenceNumberAsync(db, cancellationToken);
        var now = clock.GetUtcNow();
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            SequenceNumber = sequenceNumber,
            Id = Guid.CreateVersion7(now),
            Type = TEvent.Subject,
            Payload = payload,
            OrderingKey = orderingKey,
            InitiatedBy = actor.Actor.InitiatorId,
            OccurredAt = now,
            TraceParent = Activity.Current?.Id,
        });
    }

    public static async Task<long> NextSequenceNumberAsync(DbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var sequence = db.Model.GetSequences().Single(s => s.Name == OutboxMessage.SequenceName);
        var name = sequence.Schema is { } schema ? $"{Quote(schema)}.{Quote(sequence.Name)}" : Quote(sequence.Name);

        var database = db.Database;
        await database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT NEXT VALUE FOR {name};";
            command.Transaction = database.CurrentTransaction?.GetDbTransaction();
            return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
        }
        finally
        {
            await database.CloseConnectionAsync();
        }
    }

    private static string Quote(string identifier) => $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
}
