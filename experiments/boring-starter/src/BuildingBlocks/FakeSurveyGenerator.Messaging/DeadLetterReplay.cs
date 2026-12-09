using System.ComponentModel.DataAnnotations;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Messaging;

public sealed class DeadLetterReplayOptions
{
    public const string SectionName = "DeadLetterReplay";

    public static IDictionary<string, string> SwitchMappings { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["--subscription"] = $"{SectionName}:{nameof(Subscription)}",
        ["--subject"] = $"{SectionName}:{nameof(Subject)}",
        ["--since"] = $"{SectionName}:{nameof(Since)}",
        ["--max"] = $"{SectionName}:{nameof(Max)}",
        ["--dry-run"] = $"{SectionName}:{nameof(DryRun)}",
    };

    [Required]
    [RegularExpression(@"^[^/\s]+/[^/\s]+$", ErrorMessage = "Use --subscription <topic>/<subscription>.")]
    public string? Subscription { get; set; }

    public string? Subject { get; set; }

    public DateTimeOffset? Since { get; set; }

    [Range(1, 10_000)]
    public int Max { get; set; } = 100;

    public bool DryRun { get; set; }

    internal string Topic => Subscription![..Subscription!.IndexOf('/', StringComparison.Ordinal)];

    internal string SubscriptionName => Subscription![(Subscription!.IndexOf('/', StringComparison.Ordinal) + 1)..];
}

[OptionsValidator]
public sealed partial class DeadLetterReplayOptionsValidator : IValidateOptions<DeadLetterReplayOptions>;

public sealed partial class DeadLetterReplay(ServiceBusClient client, IOptions<DeadLetterReplayOptions> options, ILogger<DeadLetterReplay> logger)
{
    private static readonly TimeSpan s_receiveWait = TimeSpan.FromSeconds(5);

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        await using var receiver = client.CreateReceiver(settings.Topic, settings.SubscriptionName, new ServiceBusReceiverOptions
        {
            SubQueue = SubQueue.DeadLetter,
            ReceiveMode = ServiceBusReceiveMode.PeekLock,
        });

        return settings.DryRun
            ? await ListAsync(receiver, settings, cancellationToken)
            : await ReplayAsync(receiver, settings, cancellationToken);
    }

    private async Task<int> ListAsync(ServiceBusReceiver receiver, DeadLetterReplayOptions settings, CancellationToken cancellationToken)
    {
        var matched = 0;
        long? from = null;
        while (matched < settings.Max)
        {
            var batch = await receiver.PeekMessagesAsync(100, from, cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var message in batch.Where(m => Matches(m, settings)).Take(settings.Max - matched))
            {
                matched++;
                LogWouldReplay(logger, message.MessageId, message.Subject, message.DeadLetterReason);
            }

            from = batch[^1].SequenceNumber + 1;
        }

        LogDone(logger, "would replay", matched, settings.Subscription!);
        return matched;
    }

    private async Task<int> ReplayAsync(ServiceBusReceiver receiver, DeadLetterReplayOptions settings, CancellationToken cancellationToken)
    {
        await using var sender = client.CreateSender(settings.Topic);
        var replayed = new Dictionary<string, int>(StringComparer.Ordinal);
        var seen = new HashSet<long>();
        var total = 0;
        while (total < settings.Max)
        {
            var batch = await receiver.ReceiveMessagesAsync(Math.Min(100, settings.Max - total), s_receiveWait, cancellationToken);
            if (batch.Count == 0 || batch.All(message => seen.Contains(message.SequenceNumber)))
            {
                break;   // empty, or only messages this run already left alone
            }

            foreach (var message in batch)
            {
                if (!seen.Add(message.SequenceNumber) || !Matches(message, settings) || total >= settings.Max)
                {
                    await receiver.AbandonMessageAsync(message, cancellationToken: cancellationToken);
                    continue;
                }

                await sender.SendMessageAsync(Copy(message, settings.SubscriptionName), cancellationToken);
                await receiver.CompleteMessageAsync(message, cancellationToken);
                total++;
                replayed[message.Subject ?? ""] = replayed.GetValueOrDefault(message.Subject ?? "") + 1;
            }
        }

        foreach (var (subject, count) in replayed)
        {
            LogReplayedSubject(logger, count, subject, settings.Subscription!);
        }

        LogDone(logger, "replayed", total, settings.Subscription!);
        return total;
    }

    private static bool Matches(ServiceBusReceivedMessage message, DeadLetterReplayOptions settings) =>
        (settings.Subject is null || string.Equals(message.Subject, settings.Subject, StringComparison.Ordinal))
        && (settings.Since is null || message.EnqueuedTime >= settings.Since);

    public static ServiceBusMessage Copy(ServiceBusReceivedMessage deadLetter, string subscription)
    {
        ArgumentNullException.ThrowIfNull(deadLetter);
        var copy = new ServiceBusMessage(deadLetter.Body)
        {
            MessageId = Guid.CreateVersion7().ToString(),
            Subject = deadLetter.Subject,
            SessionId = deadLetter.SessionId,
            ContentType = deadLetter.ContentType,
            CorrelationId = deadLetter.CorrelationId,
        };
        foreach (var (key, value) in deadLetter.ApplicationProperties.Where(p => !p.Key.StartsWith("DeadLetter", StringComparison.Ordinal)))
        {
            copy.ApplicationProperties[key] = value;
        }

        copy.ApplicationProperties[MessageProperties.ReplayTo] = subscription;
        copy.ApplicationProperties[MessageProperties.OriginalMessageId] =
            deadLetter.ApplicationProperties.TryGetValue(MessageProperties.OriginalMessageId, out var original) && original is string id
                ? id
                : deadLetter.MessageId;
        return copy;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Would replay {MessageId} ({Subject}), dead-lettered for: {Reason}")]
    private static partial void LogWouldReplay(ILogger logger, string messageId, string? subject, string? reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Replayed {Count} {Subject} message(s) to {Subscription}.")]
    private static partial void LogReplayedSubject(ILogger logger, int count, string subject, string subscription);

    [LoggerMessage(Level = LogLevel.Information, Message = "Dead-letter replay {Outcome} {Count} message(s) for {Subscription}.")]
    private static partial void LogDone(ILogger logger, string outcome, int count, string subscription);
}
