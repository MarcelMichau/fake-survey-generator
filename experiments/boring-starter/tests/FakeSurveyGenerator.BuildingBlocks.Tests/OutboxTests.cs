using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class OutboxTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    public async Task Add_EmptyOrderingKey_Throws(string? key)
    {
        using var host = BuildHost();
        using var scope = host.Services.CreateScope();
        var (db, outbox) = Resolve(scope);

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(() => outbox.AddAsync(db, new ThingHappenedV1(key!, "small"), CancellationToken.None));

        StringAssert.Contains(exception.Message, "ordering key");
        Assert.IsEmpty(db.ChangeTracker.Entries<OutboxMessage>());
    }

    [TestMethod]
    public async Task Add_OrderingKeyLongerThanASessionId_Throws()
    {
        using var host = BuildHost();
        using var scope = host.Services.CreateScope();
        var (db, outbox) = Resolve(scope);

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => outbox.AddAsync(db, new ThingHappenedV1(new string('k', OutboxMessage.MaxOrderingKeyLength + 1), "small"), CancellationToken.None));

        StringAssert.Contains(exception.Message, ThingHappenedV1.Subject);
        Assert.IsEmpty(db.ChangeTracker.Entries<OutboxMessage>());
    }

    [TestMethod]
    public async Task Add_PayloadOverTheLimit_Throws()
    {
        using var host = BuildHost();
        using var scope = host.Services.CreateScope();
        var (db, outbox) = Resolve(scope);

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => outbox.AddAsync(db, new ThingHappenedV1("key", new string('x', OutboxMessage.MaxPayloadBytes)), CancellationToken.None));

        StringAssert.Contains(exception.Message, "payload");
        Assert.IsEmpty(db.ChangeTracker.Entries<OutboxMessage>());
    }

    private static IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration["ConnectionStrings:app-db"] = "Server=unused;Database=unused;Integrated Security=true";
        builder.AddModuleDbContext<OutboxDbContext>("things");
        builder.Services.AddOutboxMessaging(new IntegrationEventRegistry(
            [new MessagingDescription("things", [PublishedIntegrationEvent.For(ThingEventsJsonContext.Default.ThingHappenedV1)], [])]));
        return builder.Build();
    }

    private static (OutboxDbContext Db, Outbox Outbox) Resolve(IServiceScope scope)
    {
        scope.ServiceProvider.GetRequiredService<IActorContext>().Use(new Actor("test", ActorType.System));
        return (scope.ServiceProvider.GetRequiredService<OutboxDbContext>(), scope.ServiceProvider.GetRequiredService<Outbox>());
    }

    private sealed class OutboxDbContext(DbContextOptions<OutboxDbContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model) => model.AddOutbox().AddAuditEntries();
    }
}

public sealed record ThingHappenedV1(string Key, string Text) : IIntegrationEvent
{
    public static string Subject => "things.thing-happened.v1";

    public string OrderingKey => Key;
}

[JsonSerializable(typeof(ThingHappenedV1))]
internal sealed partial class ThingEventsJsonContext : JsonSerializerContext;
