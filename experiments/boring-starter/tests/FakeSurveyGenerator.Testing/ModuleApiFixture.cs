using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Platform.Idempotency;

namespace FakeSurveyGenerator.Testing;

public sealed class ModuleApiFixture : IAsyncDisposable
{
    private SqlServerFixture? _sql;
    private ApiFactory? _api;
    private MetricTagRecorder? _metrics;

    public ApiFactory Api => _api ?? throw new InvalidOperationException("The assembly fixture didn't start.");

    public SqlServerFixture Sql => _sql ?? throw new InvalidOperationException("The assembly fixture didn't start.");

    public async Task StartAsync<TAppHost, TContext>(CancellationToken cancellationToken,
        Func<IReadOnlyDictionary<string, string?>, ApiFactory>? createApi = null)
        where TAppHost : class
        where TContext : DbContext
    {
        _metrics = new MetricTagRecorder();
        try
        {
            _sql = await SqlServerFixture.StartAsync<TAppHost>(cancellationToken);
            _api = createApi?.Invoke(Sql.Settings) ?? new ApiFactory(Sql.Settings);

            await using var scope = Api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.MigrateAsync(cancellationToken);
            await scope.ServiceProvider.GetRequiredService<TContext>().Database.MigrateAsync(cancellationToken);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public IntegrationEventRegistry RegistryFor(MessagingDescription consumer)
    {
        ArgumentNullException.ThrowIfNull(consumer);
        var modules = Api.Services.GetRequiredService<IntegrationEventRegistry>().Modules;
        var sources = consumer.Subscriptions.Select(subscription => subscription.Topic).ToHashSet(StringComparer.Ordinal);
        return new IntegrationEventRegistry([
            consumer,
            .. modules.Where(module => module.Topic != consumer.Topic && sources.Contains(module.Topic))
                .Select(module => module with { Subscriptions = [] })
        ]);
    }

    public IReadOnlyList<string> MetricViolations => _metrics?.Violations ?? [];

    public async ValueTask DisposeAsync()
    {
        await using var sql = _sql;
        await using var api = _api;
        using var metrics = _metrics;
        _sql = null;
        _api = null;
        _metrics = null;
    }
}
