using System.Net;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace FakeSurveyGenerator.SystemTests;

[TestClass]
public sealed class PlatformTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Application_Started_MigrationsSucceededAndTheApiIsReady()
    {
        var migrations = await AppFixture.App.ResourceNotifications.WaitForResourceAsync(
            "migrations", e => KnownResourceStates.TerminalStates.Contains(e.Snapshot.State?.Text), TestContext.CancellationToken);
        Assert.AreEqual(0, migrations.Snapshot.ExitCode);

        using var client = AppFixture.App.CreateHttpClient("api");
        using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.CancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, ready.StatusCode);
    }

    [TestMethod]
    public async Task SmokeTest_Started_ExitsWithSuccess()
    {
        var result = await AppFixture.App.ResourceCommands.ExecuteCommandAsync("smoke-test", KnownResourceCommands.StartCommand, TestContext.CancellationToken);
        Assert.IsTrue(result.Success, result.Message);

        var smokeTest = await AppFixture.App.ResourceNotifications.WaitForResourceAsync(
            "smoke-test", e => KnownResourceStates.TerminalStates.Contains(e.Snapshot.State?.Text), TestContext.CancellationToken);
        Assert.AreEqual(0, smokeTest.Snapshot.ExitCode);
    }

    [TestMethod]
    [DataRow("housekeeping")]
    [DataRow("audit-retention")]
    public async Task ScheduledJob_Started_ExitsWithSuccess(string job) =>
        Assert.AreEqual(0, await AppFixture.RunJobAsync(job, TestContext.CancellationToken));
}
