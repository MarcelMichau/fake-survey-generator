using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Modularity.Persistence;

public static class ModuleDatabase
{
    public const string ConnectionName = "app-db";

    public static IHostApplicationBuilder AddModuleDbContext<TContext>(this IHostApplicationBuilder builder, string schema)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        builder.Services.AddCurrentActor();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddDbContext<TContext>((services, options) => options
            .UseSqlServer(builder.Configuration.GetConnectionString(ConnectionName), sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", schema))
            .AddInterceptors(new DomainEventsAndAuditInterceptor(services, services.GetRequiredService<ICurrentActor>(), services.GetRequiredService<TimeProvider>())));

        // Aspire's documented way to add health checks, retries and telemetry to a context we register ourselves.
        builder.EnrichSqlServerDbContext<TContext>();
        return builder;
    }

    public static IHostApplicationBuilder AddMigrations<TContext>(this IHostApplicationBuilder builder) where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddSingleton<IDatabaseMigration, DatabaseMigration<TContext>>();
        return builder;
    }

    public static ModelConfigurationBuilder AddModuleConventions(this ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.IgnoreAny<IReadOnlyList<IDomainEvent>>();
        return configurationBuilder;
    }

    public static ModelBuilder MapAggregateRowVersions(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => t.ClrType.IsAssignableTo(typeof(AggregateRoot)) && !t.IsOwned()))
        {
            modelBuilder.Entity(entityType.ClrType).Property(nameof(AggregateRoot.RowVersion)).IsRowVersion();
        }

        return modelBuilder;
    }
}

public interface IDatabaseMigration
{
    string Name { get; }

    Task<IReadOnlyList<string>> ApplyAsync(IServiceProvider services, CancellationToken cancellationToken);
}

internal sealed class DatabaseMigration<TContext> : IDatabaseMigration where TContext : DbContext
{
    public string Name => typeof(TContext).Name;

    public async Task<IReadOnlyList<string>> ApplyAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();

        await db.Database.CreateExecutionStrategy().ExecuteAsync(db, (context, ct) => context.Database.MigrateAsync(ct), cancellationToken);
        return pending;
    }
}
