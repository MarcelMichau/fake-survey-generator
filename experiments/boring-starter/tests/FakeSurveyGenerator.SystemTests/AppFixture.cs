using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using FakeSurveyGenerator.AppHost;
using FakeSurveyGenerator.Testing;

[assembly: DoNotParallelize]

namespace FakeSurveyGenerator.SystemTests;

[TestClass]
public static partial class AppFixture
{
    private static DistributedApplication? s_app;

    public static DistributedApplication App => s_app ?? throw new InvalidOperationException("The assembly fixture didn't start.");

    [AssemblyInitialize]
    public static async Task StartAsync(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            s_app = await StartupDiagnostics.StartWithOneRetryAsync("The AppHost", _ => StartOnceAsync(context.CancellationToken));
        }
        catch
        {
            await StopStubsAsync();
            throw;
        }
    }

    private static async Task<DistributedApplication> StartOnceAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));   // first run pulls SQL Server and the emulator

        var builder = await DistributedApplicationTestingBuilder.CreateAsync<ApplicationHost>(timeout.Token);
        await StopStubsAsync();
        await ReplaceExternalServicesAsync(builder, timeout.Token);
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
        try
        {
            if (s_app is not null)
            {
                await s_app.DisposeAsync();
                s_app = null;
            }
        }
        finally
        {
            await StopStubsAsync();
        }
    }

    public static async Task StopWorkerAsync(CancellationToken cancellationToken)
    {
        var result = await App.ResourceCommands.ExecuteCommandAsync("worker", KnownResourceCommands.StopCommand, cancellationToken);
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stopped.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var state = await App.ResourceNotifications.WaitForResourceAsync(
                "worker", [KnownResourceStates.Exited, KnownResourceStates.Finished, KnownResourceStates.NotStarted], stopped.Token);
            if (!result.Success)
            {
                Console.WriteLine($"Aspire reported '{result.Message}' but the Worker reached {state}.");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var state = App.ResourceNotifications.TryGetCurrentState("worker", out var current) ? current.Snapshot.State?.Text : null;
            Assert.Fail($"Worker did not stop within 30 seconds of the command. Last state: {state ?? "unknown"}. Command success: {result.Success}. {result.Message}");
        }
    }

    public static async Task StartWorkerAsync(CancellationToken cancellationToken)
    {
        var result = await App.ResourceCommands.ExecuteCommandAsync("worker", KnownResourceCommands.StartCommand, cancellationToken);
        Assert.IsTrue(result.Success, result.Message);
        using var running = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        running.CancelAfter(TimeSpan.FromSeconds(60));
        await App.ResourceNotifications.WaitForResourceAsync("worker", KnownResourceStates.Running, running.Token);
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
