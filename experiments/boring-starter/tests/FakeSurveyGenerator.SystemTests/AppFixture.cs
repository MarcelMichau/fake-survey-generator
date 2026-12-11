using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using FakeSurveyGenerator.AppHost;
using FakeSurveyGenerator.Testing;

[assembly: DoNotParallelize]

namespace FakeSurveyGenerator.SystemTests;

[TestClass]
public static class AppFixture
{
    private static DistributedApplication? s_app;

    public static DistributedApplication App => s_app ?? throw new InvalidOperationException("The assembly fixture didn't start.");

    [AssemblyInitialize]
    public static async Task StartAsync(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        s_app = await StartupDiagnostics.StartWithOneRetryAsync("The AppHost", _ => StartOnceAsync(context.CancellationToken));
    }

    private static async Task<DistributedApplication> StartOnceAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));   // first run pulls SQL Server and the emulator

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<ApplicationHost>(timeout.Token);
        foreach (var container in builder.Resources.OfType<ContainerResource>())
        {
            // Fresh state per run, and no clash with a developer's local data volumes.
            foreach (var mount in container.Annotations.OfType<ContainerMountAnnotation>().ToList())
            {
                container.Annotations.Remove(mount);
            }
        }

        var api = builder.Resources.OfType<IResourceWithEnvironment>().Single(resource => resource.Name == "api");
        builder.CreateResourceBuilder(api).WithEnvironment(environment =>
        {
            foreach (var (key, value) in TestTokens.ApiSettings)
            {
                environment.EnvironmentVariables[key.Replace(":", "__", StringComparison.Ordinal)] = value ?? "";
            }
        });

        var app = await builder.BuildAsync(timeout.Token);
        try
        {
            await app.StartAsync(timeout.Token);
            await app.ResourceNotifications.WaitForResourceHealthyAsync("api", timeout.Token);
            await app.ResourceNotifications.WaitForResourceAsync("worker", KnownResourceStates.Running, timeout.Token);
            return app;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            var failure = await StartupDiagnostics.DescribeAsync(app, "The AppHost", error);
            await app.DisposeAsync();
            throw failure;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    [AssemblyCleanup]
    public static async Task StopAsync()
    {
        if (s_app is not null)
        {
            await s_app.DisposeAsync();
            s_app = null;
        }
    }

    public static async Task<int?> RunJobAsync(string job, CancellationToken cancellationToken)
    {
        var started = await App.ResourceCommands.ExecuteCommandAsync(job, KnownResourceCommands.StartCommand, cancellationToken);
        Assert.IsTrue(started.Success, started.Message);
        var finished = await App.ResourceNotifications.WaitForResourceAsync(
            job, e => KnownResourceStates.TerminalStates.Contains(e.Snapshot.State?.Text), cancellationToken);
        return finished.Snapshot.ExitCode;
    }

    public static HttpClient UserClient(string objectId, params string[] scopes)
    {
        var client = App.CreateHttpClient("api");
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.ForUser(objectId, scopes));
        return client;
    }

    /// <summary>Polls until <paramref name="condition"/> holds; Aspire tests never use fixed sleeps.</summary>
    public static async Task EventuallyAsync(Func<Task<bool>> condition, string what, CancellationToken cancellationToken, TimeSpan? within = null)
    {
        ArgumentNullException.ThrowIfNull(condition);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(within ?? TimeSpan.FromSeconds(60));
        try
        {
            while (!await condition())
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250), timeout.Token);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Assert.Fail($"Timed out waiting for {what}.");
        }
    }
}
