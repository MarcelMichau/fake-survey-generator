using System.Text.Json.Serialization.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Messaging;

public sealed record MessagingDescription(
    string Topic, IReadOnlyList<PublishedIntegrationEvent> Publications, IReadOnlyList<SubscriptionDescription> Subscriptions);

public sealed class PublishedIntegrationEvent
{
    private PublishedIntegrationEvent(string subject, JsonTypeInfo json)
    {
        Subject = subject;
        Json = json;
    }

    public string Subject { get; }
    internal JsonTypeInfo Json { get; }

    public static PublishedIntegrationEvent For<TEvent>(JsonTypeInfo<TEvent> json) where TEvent : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(json);
        return new(TEvent.Subject, json);
    }
}

public sealed class IntegrationEventConsumer
{
    private IntegrationEventConsumer(
        string subject, Type eventType, Type handlerType, Type dbContextType,
        Action<IServiceCollection> register,
        Func<IServiceProvider, object, CancellationToken, Task<HandleResult>> invoke)
    {
        Subject = subject;
        EventType = eventType;
        HandlerType = handlerType;
        DbContextType = dbContextType;
        Register = register;
        Invoke = invoke;
    }

    public string Subject { get; }
    public Type EventType { get; }
    public Type HandlerType { get; }
    internal Type DbContextType { get; }
    internal Action<IServiceCollection> Register { get; }
    internal Func<IServiceProvider, object, CancellationToken, Task<HandleResult>> Invoke { get; }

    public static IntegrationEventConsumer For<TEvent, THandler, TDbContext>()
        where TEvent : IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
        where TDbContext : DbContext =>
        new(TEvent.Subject, typeof(TEvent), typeof(THandler), typeof(TDbContext),
            static services => services.TryAddScoped<THandler>(),
            static (provider, integrationEvent, cancellationToken) =>
                provider.GetRequiredService<THandler>().HandleAsync((TEvent)integrationEvent, cancellationToken));
}

public sealed record SubscriptionDescription(string Topic, string Name, IReadOnlyList<IntegrationEventConsumer> Consumers, bool Ordered = false)
{
    private static string Quote(string value) => $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    public string SqlFilter => Consumers.Count == 0
        ? "1 = 0"
        : $"sys.Label IN ({string.Join(", ", Consumers.Select(consumer => Quote(consumer.Subject)))}) AND ({MessageProperties.DeliverTo} IS NULL OR {MessageProperties.DeliverTo} = {Quote(Name)})";
}
