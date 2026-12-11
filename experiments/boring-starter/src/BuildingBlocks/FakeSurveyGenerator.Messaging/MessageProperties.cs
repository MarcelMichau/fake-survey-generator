using System.Diagnostics;
using Azure.Messaging.ServiceBus;

namespace FakeSurveyGenerator.Messaging;

public static class MessageProperties
{
    public const string InitiatedBy = "initiated-by";

    public const string TraceParent = "traceparent";

    public const string DeliverTo = "DeliverTo";

    public const string OriginalMessageId = "OriginalMessageId";

    public const string RedeliveryCount = "RedeliveryCount";
}

public static class OutboxMessageMapping
{
    public static ServiceBusMessage ToServiceBusMessage(this OutboxMessage row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var message = new ServiceBusMessage(BinaryData.FromString(row.Payload))
        {
            MessageId = row.Id.ToString(),
            Subject = row.Type,
            ContentType = "application/json",
            SessionId = row.OrderingKey,
            CorrelationId = ActivityContext.TryParse(row.TraceParent, null, out var context) ? context.TraceId.ToString() : null,
            ApplicationProperties = { [MessageProperties.InitiatedBy] = row.InitiatedBy },
        };
        if (row.TraceParent is not null)
        {
            message.ApplicationProperties[MessageProperties.TraceParent] = row.TraceParent;
        }

        return message;
    }
}
