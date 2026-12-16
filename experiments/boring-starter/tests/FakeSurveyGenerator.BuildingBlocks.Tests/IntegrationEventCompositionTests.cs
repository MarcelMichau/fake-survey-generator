using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class IntegrationEventCompositionTests
{
    [TestMethod]
    public void Compose_CrossModuleConsumer_DerivesFilterAndRegistersTheWorkerHandler()
    {
        var subscription = new SubscriptionDescription("publisher", "receiver", [Consumer()]);
        var registry = new IntegrationEventRegistry([Publisher(), new("consumer", [], [subscription])]);

        Assert.AreEqual("sys.Label IN ('publisher.placed.v1') AND (DeliverTo IS NULL OR DeliverTo = 'receiver')", subscription.SqlFilter);
        var publisherServices = new ServiceCollection().AddOutboxMessaging(registry);
        Assert.IsTrue(publisherServices.Any(service => service.ServiceType == typeof(Outbox)));
        Assert.IsFalse(publisherServices.Any(service => service.ServiceType == typeof(ConsumerHandler)));
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddIntegrationEventDispatch(registry);
        using var worker = builder.Build();
        using var scope = worker.Services.CreateScope();
        Assert.IsNotNull(scope.ServiceProvider.GetRequiredService<ConsumerHandler>());
        Assert.IsNotNull(worker.Services.GetRequiredService<IntegrationEventDispatcher>());
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("null")]
    public async Task Dispatch_CrossModuleInvalidBody_NamesThePublishedContract(string body)
    {
        var consumer = new MessagingDescription("consumer", [], [new("publisher", "receiver", [Consumer()])]);
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddIntegrationEventDispatch(new IntegrationEventRegistry([Publisher(), consumer]));
        using var worker = builder.Build();
        var dispatcher = worker.Services.GetRequiredService<IntegrationEventDispatcher>();
        var message = new IncomingMessage("id", PublishedEvent.Subject, System.Text.Encoding.UTF8.GetBytes(body), null);

        var result = await dispatcher.DispatchAsync("consumer", message, CancellationToken.None);

        var poison = Assert.IsInstanceOfType<Poison>(result.Value);
        StringAssert.Contains(poison.Reason, nameof(PublishedEvent));
    }

    [TestMethod]
    public void Compose_TwoContractsForTheSameSubject_NamesBothPublishers()
    {
        var other = new MessagingDescription("other", [PublishedIntegrationEvent.For(CompositionTestJsonContext.Default.ConflictingEvent)], []);
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => new IntegrationEventRegistry([Publisher(), other]));

        StringAssert.Contains(exception.Message, "'other' declares subject 'publisher.placed.v1', already declared by 'publisher'");
    }

    [TestMethod]
    public void Compose_ConsumerWithoutPublication_NamesTheModuleAndSubject()
    {
        var consumer = new MessagingDescription("consumer", [], [new("publisher", "consumer", [Consumer()])]);
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => new IntegrationEventRegistry([new("publisher", [], []), consumer]));

        StringAssert.Contains(exception.Message, "'consumer' consumes 'publisher.placed.v1'");
    }

    [TestMethod]
    public void Compose_ConsumerOnTheWrongTopic_NamesTheTopicAndSubject()
    {
        var consumer = new MessagingDescription("consumer", [], [new("other", "consumer", [Consumer()])]);
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            new IntegrationEventRegistry([Publisher(), new("other", [], []), consumer]));

        StringAssert.Contains(exception.Message, "'publisher.placed.v1'");
        StringAssert.Contains(exception.Message, "not declared on topic 'other'");
    }

    [TestMethod]
    public void Compose_SubscriptionWithoutAHandler_NamesTheModuleAndSubscription()
    {
        var consumer = new MessagingDescription("consumer", [], [new("publisher", "consumer", [])]);
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => new IntegrationEventRegistry([Publisher(), consumer]));

        StringAssert.Contains(exception.Message, "'consumer' declares subscription 'publisher/consumer' without a handler");
    }

    [TestMethod]
    public void Compose_DuplicateConsumerWithinOneModule_NamesTheModuleAndSubject()
    {
        var consumer = new MessagingDescription("consumer", [],
            [new("publisher", "first", [Consumer()]), new("publisher", "second", [Consumer()])]);
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => new IntegrationEventRegistry([Publisher(), consumer]));

        StringAssert.Contains(exception.Message, "'consumer' already has a handler for 'publisher.placed.v1'");
    }

    private static MessagingDescription Publisher() =>
        new("publisher", [PublishedIntegrationEvent.For(CompositionTestJsonContext.Default.PublishedEvent)], []);

    private static IntegrationEventConsumer Consumer() => IntegrationEventConsumer.For<PublishedEvent, ConsumerHandler, ConsumerDbContext>();

    private sealed class ConsumerDbContext : DbContext;

    private sealed class ConsumerHandler : IIntegrationEventHandler<PublishedEvent>
    {
        public Task<HandleResult> HandleAsync(PublishedEvent integrationEvent, CancellationToken cancellationToken) =>
            Task.FromResult<HandleResult>(new Handled());
    }
}

internal sealed record PublishedEvent(string OrderingKey) : IIntegrationEvent
{
    public static string Subject => "publisher.placed.v1";
}

internal sealed record ConflictingEvent(string OrderingKey) : IIntegrationEvent
{
    public static string Subject => PublishedEvent.Subject;
}

[JsonSerializable(typeof(PublishedEvent))]
[JsonSerializable(typeof(ConflictingEvent))]
internal sealed partial class CompositionTestJsonContext : JsonSerializerContext;
