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

    private readonly List<IAsyncDisposable> _processors = [];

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
                processor.ProcessMessageAsync += args => HandleAsync(module, subscription, args.Message, new Settlement(
                    args.CompleteMessageAsync, args.AbandonMessageAsync, args.DeadLetterMessageAsync), args.CancellationToken);
                processor.ProcessErrorAsync += args => OnErrorAsync(subscription, args);
                _processors.Add(processor);
                await processor.StartProcessingAsync(cancellationToken);
            }
            else
            {
                var processor = client.CreateProcessor(subscription.Topic, subscription.Name, new ServiceBusProcessorOptions
                {
                    AutoCompleteMessages = false,
                    MaxConcurrentCalls = settings.MaxConcurrency,
                    MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(5),
                });
                processor.ProcessMessageAsync += args => HandleAsync(module, subscription, args.Message, new Settlement(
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

    private async Task HandleAsync(string module, SubscriptionDescription subscription, ServiceBusReceivedMessage message, Settlement settle, CancellationToken cancellationToken)
    {
        DispatchOutcome outcome;
        try
        {
            outcome = await s_retry.ExecuteAsync(
                async token => await dispatcher.DispatchAsync(module, ToIncoming(message), token), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogHandlingFailed(logger, exception, message.MessageId, subscription.Name, message.DeliveryCount);
            await settle.Abandon(message, null, CancellationToken.None);
            return;
        }

        switch (outcome)
        {
            case Handled or Duplicate:
                await settle.Complete(message, CancellationToken.None);
                break;
            case RetryLater retry:
                LogRetryLater(logger, message.MessageId, subscription.Name, retry.Reason);
                await settle.Abandon(message, null, CancellationToken.None);
                break;
            case Poison poison:
                LogPoison(logger, message.MessageId, subscription.Name, poison.Reason);
                await settle.DeadLetter(message, "poison", poison.Reason, CancellationToken.None);
                break;
        }
    }

    private Task OnErrorAsync(SubscriptionDescription subscription, ProcessErrorEventArgs args)
    {
        LogProcessorError(logger, args.Exception, subscription.Topic, subscription.Name, args.ErrorSource.ToString());
        return Task.CompletedTask;
    }

    private static string? Property(ServiceBusReceivedMessage message, string name) =>
        message.ApplicationProperties.TryGetValue(name, out var value) ? value?.ToString() : null;

    private sealed record Settlement(
        Func<ServiceBusReceivedMessage, CancellationToken, Task> Complete,
        Func<ServiceBusReceivedMessage, IDictionary<string, object>?, CancellationToken, Task> Abandon,
        Func<ServiceBusReceivedMessage, string, string, CancellationToken, Task> DeadLetter);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processing {Topic}/{Subscription} (ordered: {Ordered}).")]
    private static partial void LogStarted(ILogger logger, string topic, string subscription, bool ordered);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} on {Subscription} failed after retries (delivery {DeliveryCount}); abandoned.")]
    private static partial void LogHandlingFailed(ILogger logger, Exception exception, string messageId, string subscription, int deliveryCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} on {Subscription} will be retried: {Reason}")]
    private static partial void LogRetryLater(ILogger logger, string messageId, string subscription, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} on {Subscription} dead-lettered: {Reason}")]
    private static partial void LogPoison(ILogger logger, string messageId, string subscription, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Service Bus processor error on {Topic}/{Subscription} ({Source}).")]
    private static partial void LogProcessorError(ILogger logger, Exception exception, string topic, string subscription, string source);
}
