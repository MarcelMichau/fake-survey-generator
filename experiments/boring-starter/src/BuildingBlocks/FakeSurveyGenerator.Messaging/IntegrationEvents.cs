using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.Messaging;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711", Justification = "The name used throughout design-messaging.md; not a .NET event handler delegate.")]
public interface IIntegrationEventHandler<in TEvent> where TEvent : IIntegrationEvent
{
    Task<HandleResult> HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

public sealed record Handled;

public sealed record RetryLater(string Reason, TimeSpan? After = null);

public sealed record Poison(string Reason);

public union HandleResult(Handled, RetryLater, Poison);

public sealed record Duplicate;

public union DispatchOutcome(Handled, Duplicate, RetryLater, Poison);

public sealed record IncomingMessage(
    string MessageId,
    string Subject,
    ReadOnlyMemory<byte> Body,
    string? InitiatedBy,
    string? OriginalMessageId = null,
    string? TraceParent = null)
{
    public string InboxKey => OriginalMessageId ?? MessageId;
}
