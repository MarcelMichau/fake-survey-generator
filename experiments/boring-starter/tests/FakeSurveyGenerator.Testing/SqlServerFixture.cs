using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace FakeSurveyGenerator.Testing;

/// <summary>
/// One SQL Server container per test assembly, started from a SQL-only test AppHost (S08: the parameterless testing
/// builder can't find AppHost metadata in a standalone test project). Start it from <c>[AssemblyInitialize]</c> and
/// dispose it from <c>[AssemblyCleanup]</c>.
/// </summary>
public sealed class SqlServerFixture : IAsyncDisposable
{
    public const string DatabaseName = "app-db";

    private readonly DistributedApplication _app;

    private SqlServerFixture(DistributedApplication app, string connectionString)
    {
        _app = app;
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { [$"ConnectionStrings:{DatabaseName}"] = ConnectionString };

    public static async Task<SqlServerFixture> StartAsync<TAppHost>(CancellationToken cancellationToken) where TAppHost : class
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(6));   // first run pulls the SQL Server image

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<TAppHost>(timeout.Token);
        var app = await builder.BuildAsync(timeout.Token);
        try
        {
            await app.StartAsync(timeout.Token);
            await app.ResourceNotifications.WaitForResourceHealthyAsync(DatabaseName, timeout.Token);
            var connectionString = await app.GetConnectionStringAsync(DatabaseName, timeout.Token)
                ?? throw new InvalidOperationException($"The {DatabaseName} database has no connection string.");
            return new SqlServerFixture(app, connectionString);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
