using FakeSurveyGenerator.Surveys.Persistence;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public static class SurveysApi
{
    private static readonly ModuleApiFixture s_fixture = new();

    public static ApiFactory Api => s_fixture.Api;

    public static IReadOnlyDictionary<string, string?> SqlSettings => s_fixture.Sql.Settings;

    [AssemblyInitialize]
    public static Task StartAsync(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return s_fixture.StartAsync<TestAppHost.TestAppHost, SurveysDbContext>(context.CancellationToken);
    }

    [AssemblyCleanup]
    public static async Task StopAsync()
    {
        await using var fixture = s_fixture;
        if (fixture.MetricViolations is { Count: > 0 } violations)
        {
            Assert.Fail($"Metrics keep to rule 18 (fakesurveygenerator.* names, allow-listed tags):{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
        }
    }
}
