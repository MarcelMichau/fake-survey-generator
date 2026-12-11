using System.Text;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace FakeSurveyGenerator.Testing;

public static class StartupDiagnostics
{
    private const int LinesPerResource = 40;

    public static async Task<T> StartWithOneRetryAsync<T>(string what, Func<int, Task<T>> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        try
        {
            return await start(1);
        }
        catch (StartupFailedException first)
        {
            Console.WriteLine($"{what} didn't start; retrying once.{Environment.NewLine}{first.Message}");
            return await start(2);
        }
    }

    public static async Task<StartupFailedException> DescribeAsync(DistributedApplication app, string what, Exception error)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(error);
        var report = new StringBuilder($"{what} didn't start: {error.GetType().Name}: {error.Message}");
        var logs = app.Services.GetRequiredService<ResourceLoggerService>();
        foreach (var resource in app.Services.GetRequiredService<DistributedApplicationModel>().Resources)
        {
            var state = app.ResourceNotifications.TryGetCurrentState(resource.Name, out var current)
                ? $"{current.Snapshot.State?.Text ?? "unknown"}{(current.Snapshot.HealthStatus is { } health ? $", {health}" : "")}"
                : "no state";
            report.AppendLine().Append("--- ").Append(resource.Name).Append(" (").Append(state).Append(')');
            foreach (var line in await TailAsync(logs, resource.Name))
            {
                report.AppendLine().Append("    ").Append(line);
            }
        }

        return new StartupFailedException(report.ToString(), error);
    }

    private static async Task<IReadOnlyList<string>> TailAsync(ResourceLoggerService logs, string resource)
    {
        var lines = new Queue<string>();
        using var window = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await foreach (var batch in logs.WatchAsync(resource).WithCancellation(window.Token))
            {
                foreach (var line in batch)
                {
                    lines.Enqueue(line.Content);
                    if (lines.Count > LinesPerResource)
                    {
                        lines.Dequeue();
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }

        return [.. lines];
    }
}

public sealed class StartupFailedException(string message, Exception innerException) : Exception(message, innerException);
