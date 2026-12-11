namespace FakeSurveyGenerator.Messaging;

public sealed class OutboxMessage
{
    public const int MaxOrderingKeyLength = 128;

    public const int MaxPayloadBytes = 192 * 1024;

    public const int MaxTypeLength = 200;

    public const string SequenceName = "OutboxSequence";

    public long SequenceNumber { get; init; }

    public Guid Id { get; init; }

    public required string Type { get; init; }

    public required string Payload { get; init; }

    public required string OrderingKey { get; init; }

    public required string InitiatedBy { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    public string? TraceParent { get; init; }

    public DateTimeOffset? SentAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}

public sealed class InboxMessage
{
    public required string MessageId { get; init; }

    public required string Handler { get; init; }

    public DateTimeOffset ProcessedAt { get; init; }
}
