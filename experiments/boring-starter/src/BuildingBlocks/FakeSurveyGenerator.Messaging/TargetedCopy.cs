using Azure.Messaging.ServiceBus;

namespace FakeSurveyGenerator.Messaging;

public static class TargetedCopy
{
    public static ServiceBusMessage For(ServiceBusReceivedMessage message, string subscription, int? redeliveryCount = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrEmpty(subscription);

        var copy = new ServiceBusMessage(message.Body)
        {
            MessageId = Guid.CreateVersion7().ToString(),
            Subject = message.Subject,
            SessionId = message.SessionId,
            ContentType = message.ContentType,
            CorrelationId = message.CorrelationId,
        };
        foreach (var (key, value) in message.ApplicationProperties)
        {
            if (!key.StartsWith("DeadLetter", StringComparison.Ordinal) && key != MessageProperties.RedeliveryCount)
            {
                copy.ApplicationProperties[key] = value;
            }
        }

        copy.ApplicationProperties[MessageProperties.DeliverTo] = subscription;
        copy.ApplicationProperties[MessageProperties.OriginalMessageId] =
            message.ApplicationProperties.TryGetValue(MessageProperties.OriginalMessageId, out var original) && original is string id
                ? id
                : message.MessageId;
        if (redeliveryCount is { } count)
        {
            copy.ApplicationProperties[MessageProperties.RedeliveryCount] = count;
        }

        return copy;
    }
}
