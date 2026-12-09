using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Surveys.Persistence;
using FakeSurveyGenerator.Testing;
using FakeSurveyGenerator.Platform.Idempotency;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public static class SurveysApi
{
    private static SqlServerFixture? s_sql;
    private static MetricTagRecorder? s_metrics;
    private static ApiFactory? s_api;

    public static ApiFactory Api => s_api ?? throw new InvalidOperationException("The assembly fixture didn't start.");

    public static IReadOnlyDictionary<string, string?> SqlSettings => s_sql?.Settings ?? throw new InvalidOperationException("The assembly fixture didn't start.");

    [AssemblyInitialize]
    public static async Task StartAsync(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        s_metrics = new MetricTagRecorder();
        try
        {
            s_sql = await SqlServerFixture.StartAsync<TestAppHost.TestAppHost>(context.CancellationToken);
            s_api = new ApiFactory(s_sql.Settings);

            await using var scope = s_api.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.MigrateAsync(context.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<SurveysDbContext>().Database.MigrateAsync(context.CancellationToken);
        }
        catch
        {
            await StopAsync();
            throw;
        }
    }

    [AssemblyCleanup]
    public static async Task StopAsync()
    {
        var violations = s_metrics?.Violations ?? [];
        s_metrics?.Dispose();
        s_metrics = null;

        if (s_api is not null)
        {
            await s_api.DisposeAsync();
            s_api = null;
        }

        if (s_sql is not null)
        {
            await s_sql.DisposeAsync();
            s_sql = null;
        }

        if (violations.Count > 0)
        {
            throw new AssertFailedException($"Metrics keep to rule 18 (fakesurveygenerator.* names, allow-listed tags):{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
        }
    }
}
