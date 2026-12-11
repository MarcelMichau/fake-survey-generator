using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;

namespace FakeSurveyGenerator.Messaging;

public sealed partial class SubscriptionProcessors(
    IntegrationEventRegistry registry,
    ServiceBusClient client,
    IntegrationEventDispatcher dispatcher,
    IOptions<MessagingOptions> options,
    TimeProvider clock,
    ILogger<SubscriptionProcessors> logger) : IHostedService, IAsyncDisposable
{
    private static readonly ResiliencePipeline s_retry = new ResiliencePipelineBuilder()
        .AddRetry(new Polly.Retry.RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<Exception>(exception => exception is not OperationCanceledException),
            MaxRetryAttempts = 2,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            Delay = TimeSpan.FromMilliseconds(200),
        })
        .Build();

    private static readonly Meter s_meter = new(IntegrationEventDispatcher.TelemetryName);
    private static readonly Counter<long> s_settled = s_meter.CreateCounter<long>(
        "fakesurveygenerator.messaging.settled", description: "Messages settled, by settlement: completed, redelivery-scheduled, abandoned or dead-lettered.");

    private readonly List<IAsyncDisposable> _processors = [];
    private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new(StringComparer.Ordinal);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        foreach (var (module, subscription) in registry.Modules.SelectMany(
            module => module.Subscriptions.Select(subscription => (module.Topic, subscription))))
        {
            if (subscription.Ordered)
            {
                var processor = client.CreateSessionProcessor(subscription.Topic, subscription.Name, new ServiceBusSessionProcessorOptions
                {
                    AutoCompleteMessages = false,
                    MaxConcurrentSessions = settings.MaxConcurrency,
                    MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(5),
                });
                processor.ProcessMessageAsync += args => HandleAsync(module, subscription, args.Message, new SettleActions(
                    args.CompleteMessageAsync, args.AbandonMessageAsync, args.DeadLetterMessageAsync), args.CancellationToken);
                processor.ProcessErrorAsync += args => OnErrorAsync(subscription, args);
                _processors.Add(processor);
                await processor.StartProcessingAsync(cancellationToken);
            }
            else
            {
                _senders.GetOrAdd(subscription.Topic, client.CreateSender);
                var processor = client.CreateProcessor(subscription.Topic, subscription.Name, new ServiceBusProcessorOptions
                {
                    AutoCompleteMessages = false,
                    MaxConcurrentCalls = settings.MaxConcurrency,
                    MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(5),
                });
                processor.ProcessMessageAsync += args => HandleAsync(module, subscription, args.Message, new SettleActions(
                    args.CompleteMessageAsync, args.AbandonMessageAsync, args.DeadLetterMessageAsync), args.CancellationToken);
                processor.ProcessErrorAsync += args => OnErrorAsync(subscription, args);
                _processors.Add(processor);
                await processor.StartProcessingAsync(cancellationToken);
            }

            LogStarted(logger, subscription.Topic, subscription.Name, subscription.Ordered);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var processor in _processors)
        {
            switch (processor)
            {
                case ServiceBusProcessor regular: await regular.StopProcessingAsync(cancellationToken); break;
                case ServiceBusSessionProcessor session: await session.StopProcessingAsync(cancellationToken); break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var processor in _processors)
        {
            await processor.DisposeAsync();
        }

        foreach (var sender in _senders.Values)
        {
            await sender.DisposeAsync();
        }
    }

    public static IncomingMessage ToIncoming(ServiceBusReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new IncomingMessage(
            message.MessageId,
            message.Subject ?? "",
            message.Body.ToMemory(),
            Property(message, MessageProperties.InitiatedBy),
            Property(message, MessageProperties.OriginalMessageId),
            Property(message, MessageProperties.TraceParent));
    }

    public static int RedeliveryCountOf(ServiceBusReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.ApplicationProperties.TryGetValue(MessageProperties.RedeliveryCount, out var value) && value is int count && count > 0 ? count : 0;
    }

    private async Task HandleAsync(
        string module, SubscriptionDescription subscription, ServiceBusReceivedMessage message, SettleActions settle, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var redeliveryCount = RedeliveryCountOf(message);
        Settlement settlement;
        try
        {
            var outcome = await s_retry.ExecuteAsync(
                async token => await dispatcher.DispatchAsync(module, ToIncoming(message), token), cancellationToken);
            settlement = SettlementPolicy.Decide(outcome, subscription.Ordered, redeliveryCount, message.DeliveryCount, settings.Redeliveries);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogHandlingFailed(logger, exception, message.MessageId, subscription.Name, message.DeliveryCount);
            settlement = SettlementPolicy.Decide(exception, subscription.Ordered, redeliveryCount, message.DeliveryCount, settings.Redeliveries);
        }

        var settled = await SettleAsync(subscription, message, settle, settlement, cancellationToken);

        Activity.Current?.SetTag("fakesurveygenerator.messaging.settlement", settled);
        s_settled.Add(1, new TagList { { "module", module }, { "subject", message.Subject }, { "settlement", settled } });
    }

    private async Task<string> SettleAsync(
        SubscriptionDescription subscription, ServiceBusReceivedMessage message, SettleActions settle, Settlement settlement, CancellationToken cancellationToken)
    {
        switch (settlement)
        {
            case Complete:
                await settle.Complete(message, CancellationToken.None);
                return "completed";

            case ScheduleRedelivery redelivery:
                var due = clock.GetUtcNow() + redelivery.Delay;
                try
                {
                    await _senders[subscription.Topic].ScheduleMessageAsync(
                        TargetedCopy.For(message, subscription.Name, redelivery.RedeliveryCount), due, CancellationToken.None);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogRedeliveryFailed(logger, exception, message.MessageId, subscription.Name);
                    await settle.Abandon(message, null, CancellationToken.None);
                    return "abandoned";
                }

                await settle.Complete(message, CancellationToken.None);
                LogRedeliveryScheduled(logger, message.MessageId, subscription.Name, redelivery.RedeliveryCount, due, redelivery.Reason);
                return "redelivery-scheduled";

            case AbandonAfter wait:
                LogRetryLater(logger, message.MessageId, subscription.Name, wait.Wait, wait.Reason);
                try
                {
                    await Task.Delay(wait.Wait, clock, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                }

                await settle.Abandon(message, null, CancellationToken.None);
                return "abandoned";

            case DeadLetter deadLetter:
                LogDeadLettered(logger, message.MessageId, subscription.Name, deadLetter.Reason, deadLetter.Description);
                await settle.DeadLetter(message, deadLetter.Reason, deadLetter.Description, CancellationToken.None);
                return "dead-lettered";
        }

        throw new UnreachableException();
    }

    private Task OnErrorAsync(SubscriptionDescription subscription, ProcessErrorEventArgs args)
    {
        LogProcessorError(logger, args.Exception, subscription.Topic, subscription.Name, args.ErrorSource.ToString());
        return Task.CompletedTask;
    }

    private static string? Property(ServiceBusReceivedMessage message, string name) =>
        message.ApplicationProperties.TryGetValue(name, out var value) ? value?.ToString() : null;

    private sealed record SettleActions(
        Func<ServiceBusReceivedMessage, CancellationToken, Task> Complete,
        Func<ServiceBusReceivedMessage, IDictionary<string, object>?, CancellationToken, Task> Abandon,
        Func<ServiceBusReceivedMessage, string, string, CancellationToken, Task> DeadLetter);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processing {Topic}/{Subscription} (ordered: {Ordered}).")]
    private static partial void LogStarted(ILogger logger, string topic, string subscription, bool ordered);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} on {Subscription} failed after retries (delivery {DeliveryCount}).")]
    private static partial void LogHandlingFailed(ILogger logger, Exception exception, string messageId, string subscription, int deliveryCount);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Message {MessageId} on {Subscription} will be redelivered (redelivery {RedeliveryCount}) at {Due}: {Reason}")]
    private static partial void LogRedeliveryScheduled(ILogger logger, string messageId, string subscription, int redeliveryCount, DateTimeOffset due, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scheduling a redelivery of message {MessageId} on {Subscription} failed; abandoned instead.")]
    private static partial void LogRedeliveryFailed(ILogger logger, Exception exception, string messageId, string subscription);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} on {Subscription} will be abandoned in {Wait} and retried: {Reason}")]
    private static partial void LogRetryLater(ILogger logger, string messageId, string subscription, TimeSpan wait, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} on {Subscription} dead-lettered ({Reason}): {Description}")]
    private static partial void LogDeadLettered(ILogger logger, string messageId, string subscription, string reason, string description);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Service Bus processor error on {Topic}/{Subscription} ({Source}).")]
    private static partial void LogProcessorError(ILogger logger, Exception exception, string topic, string subscription, string source);
}
