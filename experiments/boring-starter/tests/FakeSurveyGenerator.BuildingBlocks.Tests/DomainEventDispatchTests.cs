using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class DomainEventDispatchTests
{
    [TestMethod]
    public async Task SaveChanges_DispatchesMatchingHandlersInOrder_ThenAuditsFollowUpEvents()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration["ConnectionStrings:app-db"] = "Server=unused;Database=unused;Integrated Security=true";
        builder.AddModuleDbContext<EventDbContext>("events");
        builder.Services.ConfigureDbContext<EventDbContext>(options => options.AddInterceptors(new SuppressDatabaseWrite()));
        builder.Services.AddDomainEventHandler<Started, FirstHandler>();
        builder.Services.AddDomainEventHandler<Started, SecondHandler>();
        builder.Services.AddDomainEventHandler<Finished, FinishHandler>();
        builder.Services.AddDomainEventHandler<IDomainEvent, UnexpectedHandler>();
        using var host = builder.Build();
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IActorContext>().Use(new Actor("test", ActorType.System));
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var aggregate = new TestAggregate();
        db.Add(aggregate);

        await db.SaveChangesAsync();

        Assert.AreEqual(3, aggregate.Step);
        Assert.IsEmpty(aggregate.DomainEvents);
        var actions = db.ChangeTracker.Entries<AuditEntry>().Select(entry => entry.Entity.Action).ToArray();
        Assert.HasCount(2, actions);
        Assert.Contains("events.started", actions);
        Assert.Contains("events.finished", actions);
    }

    private sealed class EventDbContext(DbContextOptions<EventDbContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<TestAggregate>().Ignore(aggregate => aggregate.DomainEvents);
            model.AddAuditEntries();
        }
    }

    private sealed class SuppressDatabaseWrite : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }

    private sealed class TestAggregate : AggregateRoot
    {
        public TestAggregate() => Raise(new Started(this));
        public Guid Id { get; private init; } = Guid.NewGuid();
        public int Step { get; set; }
        public void Finish() => Raise(new Finished(this));
    }

    private sealed record Started(TestAggregate Aggregate) : IDomainEvent
    {
        public string AuditAction => "events.started";
    }

    private sealed record Finished(TestAggregate Aggregate) : IDomainEvent
    {
        public string AuditAction => "events.finished";
    }

    private sealed class FirstHandler(EventDbContext db) : IDomainEventHandler<Started>
    {
        public async Task HandleAsync(Started domainEvent, CancellationToken cancellationToken)
        {
            await Task.Yield();
            Assert.AreEqual(EntityState.Added, db.Entry(domainEvent.Aggregate).State);
            domainEvent.Aggregate.Step = 1;
            domainEvent.Aggregate.Finish();
        }
    }

    private sealed class SecondHandler : IDomainEventHandler<Started>
    {
        public Task HandleAsync(Started domainEvent, CancellationToken cancellationToken)
        {
            Assert.AreEqual(1, domainEvent.Aggregate.Step);
            domainEvent.Aggregate.Step = 2;
            return Task.CompletedTask;
        }
    }

    private sealed class FinishHandler : IDomainEventHandler<Finished>
    {
        public Task HandleAsync(Finished domainEvent, CancellationToken cancellationToken)
        {
            Assert.AreEqual(2, domainEvent.Aggregate.Step);
            domainEvent.Aggregate.Step = 3;
            return Task.CompletedTask;
        }
    }

    private sealed class UnexpectedHandler : IDomainEventHandler<IDomainEvent>
    {
        public UnexpectedHandler() => throw new InvalidOperationException("A handler for a different event type was resolved.");
        public Task HandleAsync(IDomainEvent domainEvent, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
