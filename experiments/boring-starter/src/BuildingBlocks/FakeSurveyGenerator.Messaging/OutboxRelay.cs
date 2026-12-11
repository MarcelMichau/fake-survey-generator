using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry;

namespace FakeSurveyGenerator.Messaging;

public sealed partial class OutboxRelay<TDbContext>(
    string module,
    string topic,
    ServiceBusClient client,
    IServiceScopeFactory scopes,
    IOptions<MessagingOptions> options,
    TimeProvider clock,
    ILogger<OutboxRelay<TDbContext>> logger) : BackgroundService
    where TDbContext : DbContext
{
    private static readonly ActivitySource s_activitySource = new(IntegrationEventDispatcher.TelemetryName);
    private static readonly Meter s_meter = new(IntegrationEventDispatcher.TelemetryName);
    private static readonly Counter<long> s_relayed = s_meter.CreateCounter<long>("fakesurveygenerator.outbox.relayed", description: "Outbox rows sent to Service Bus.");

    private static readonly ConcurrentDictionary<string, Backlog> s_backlog = new(StringComparer.Ordinal);
    private static readonly ObservableGauge<long> s_pending = s_meter.CreateObservableGauge(
        "fakesurveygenerator.outbox.pending", () => s_backlog.Select(entry => new Measurement<long>(entry.Value.Pending, new KeyValuePair<string, object?>("module", entry.Key))),
        description: "Unsent outbox rows.");
    private static readonly ObservableGauge<double> s_oldestAge = s_meter.CreateObservableGauge(
        "fakesurveygenerator.outbox.oldest_pending_age", () => s_backlog.Select(entry => new Measurement<double>(entry.Value.OldestAgeSeconds, new KeyValuePair<string, object?>("module", entry.Key))),
        unit: "s", description: "Age of the oldest unsent outbox row (alert #4, outbox stuck).");

    private static readonly TimeSpan s_backlogInterval = TimeSpan.FromSeconds(15);

    private readonly MessagingOptions _options = options.Value;
    private DateTimeOffset _backlogMeasuredAt = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var sender = client.CreateSender(topic);
        var connectionString = await ConnectionStringAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var held = await OutboxLock.TryAcquireAsync(connectionString, module, _options.RelayLockWait, stoppingToken);
                if (held is null)
                {
                    continue;
                }

                LogRelaying(logger, module, topic);
                var backoff = new RelayBackoff(_options.RelayPollInterval);
                try
                {
                    while (!stoppingToken.IsCancellationRequested && await held.IsHeldAsync(stoppingToken))
                    {
                        int sent;
                        try
                        {
                            sent = await RelayBatchAsync(sender, stoppingToken);
                            await MeasureBacklogAsync(stoppingToken);
                        }
                        catch (Exception exception) when (exception is not OperationCanceledException)
                        {
                            var delay = backoff.NextDelay();
                            LogRelayFailed(logger, exception, module, delay);
                            await Task.Delay(delay, clock, stoppingToken);
                            continue;
                        }

                        backoff.Reset();
                        if (sent == 0)
                        {
                            await Task.Delay(_options.RelayPollInterval, clock, stoppingToken);
                        }
                    }
                }
                finally
                {
                    s_backlog.TryRemove(module, out _);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogRelayFailed(logger, exception, module, _options.RelayPollInterval);
                await Task.Delay(_options.RelayPollInterval, clock, stoppingToken);
            }
        }
    }

    public async Task<int> RelayBatchAsync(ServiceBusSender sender, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sender);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        List<OutboxMessage> rows;
        using (SuppressInstrumentationScope.Begin())
        {
            rows = await db.Set<OutboxMessage>()
                .Where(row => row.SentAt == null)
                .OrderBy(row => row.SequenceNumber)
                .Take(_options.RelayBatchSize)
                .ToListAsync(cancellationToken);
        }

        if (rows.Count == 0)
        {
            return 0;
        }

        try
        {
            using var batch = await sender.CreateMessageBatchAsync(cancellationToken);
            foreach (var row in rows)
            {
                if (!batch.TryAddMessage(row.ToServiceBusMessage()))
                {
                    break;
                }
            }

            var attempted = Math.Max(1, batch.Count);
            rows.RemoveRange(attempted, rows.Count - attempted);
            await SendAsync(sender, batch, rows, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            foreach (var row in rows)
            {
                row.Attempts++;
                row.LastError = exception.Message.Length > 2000 ? exception.Message[..2000] : exception.Message;
            }

            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        var sentAt = clock.GetUtcNow();
        foreach (var row in rows)
        {
            row.Attempts++;
            row.SentAt = sentAt;
            row.LastError = null;
        }

        await db.SaveChangesAsync(CancellationToken.None);
        foreach (var subject in rows.GroupBy(row => row.Type))
        {
            s_relayed.Add(subject.Count(), new TagList { { "module", module }, { "subject", subject.Key } });
        }

        return rows.Count;
    }

    /// <summary>The module's unsent rows and the oldest one's age, at most every 15 seconds (metrics export every 60).</summary>
    private async Task MeasureBacklogAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (now - _backlogMeasuredAt < s_backlogInterval)
        {
            return;
        }

        _backlogMeasuredAt = now;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        using (SuppressInstrumentationScope.Begin())
        {
            var unsent = db.Set<OutboxMessage>().Where(row => row.SentAt == null);
            var pending = await unsent.LongCountAsync(cancellationToken);
            var oldest = pending == 0
                ? null
                : await unsent.OrderBy(row => row.SequenceNumber).Select(row => (DateTimeOffset?)row.OccurredAt).FirstOrDefaultAsync(cancellationToken);
            s_backlog[module] = new Backlog(pending, oldest is { } at ? Math.Max(0, (now - at).TotalSeconds) : 0);
        }

        GC.KeepAlive(s_pending);
        GC.KeepAlive(s_oldestAge);
    }

    private sealed record Backlog(long Pending, double OldestAgeSeconds);

    private async Task SendAsync(ServiceBusSender sender, ServiceBusMessageBatch batch, List<OutboxMessage> rows, CancellationToken cancellationToken)
    {
        var links = rows.Select(row => ActivityContext.TryParse(row.TraceParent, null, out var context) ? new ActivityLink(context) : default)
            .Where(link => link.Context != default);
        using var activity = s_activitySource.StartActivity($"send {topic}", ActivityKind.Producer, parentContext: default, links: links);
        activity?.SetTag("messaging.destination.name", topic);
        activity?.SetTag("messaging.batch.message_count", rows.Count);

        try
        {
            if (batch.Count == 0)
            {
                await sender.SendMessageAsync(rows[0].ToServiceBusMessage(), cancellationToken);
            }
            else
            {
                await sender.SendMessagesAsync(batch, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            activity?.AddException(exception);
            throw;
        }
    }

    private async Task<string> ConnectionStringAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        cancellationToken.ThrowIfCancellationRequested();
        return scope.ServiceProvider.GetRequiredService<TDbContext>().Database.GetConnectionString()
            ?? throw new InvalidOperationException($"{typeof(TDbContext).Name} has no connection string.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "This replica now relays the {Module} outbox to topic {Topic}.")]
    private static partial void LogRelaying(ILogger logger, string module, string topic);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Relaying the {Module} outbox failed; retrying in {Delay}.")]
    private static partial void LogRelayFailed(ILogger logger, Exception exception, string module, TimeSpan delay);
}
