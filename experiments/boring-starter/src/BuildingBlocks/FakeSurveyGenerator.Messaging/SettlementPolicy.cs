namespace FakeSurveyGenerator.Messaging;

public sealed record Complete;

public sealed record ScheduleRedelivery(TimeSpan Delay, int RedeliveryCount, string Reason);

public sealed record AbandonAfter(TimeSpan Wait, string Reason);

public sealed record DeadLetter(string Reason, string Description);

public union Settlement(Complete, ScheduleRedelivery, AbandonAfter, DeadLetter);

public static class DeadLetterReasons
{
    public const string Poison = "poison";

    public const string RetriesExhausted = "retries-exhausted";
}

public static class SettlementPolicy
{
    public static readonly TimeSpan MaxOrderedWait = TimeSpan.FromSeconds(60);

    public const int MaxDescriptionLength = 1024;

    public static Settlement Decide(DispatchOutcome outcome, bool ordered, int redeliveryCount, int deliveryCount, IReadOnlyList<TimeSpan> intervals) =>
        outcome switch
        {
            Handled or Duplicate => new Complete(),
            Poison poison => new DeadLetter(DeadLetterReasons.Poison, Truncate(poison.Reason)),
            RetryLater retry => Retry(retry.Reason, retry.After, ordered, redeliveryCount, deliveryCount, intervals),
        };

    public static Settlement Decide(Exception failure, bool ordered, int redeliveryCount, int deliveryCount, IReadOnlyList<TimeSpan> intervals)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return Retry($"{failure.GetType().FullName}: {failure.Message}", after: null, ordered, redeliveryCount, deliveryCount, intervals);
    }

    private static Settlement Retry(string reason, TimeSpan? after, bool ordered, int redeliveryCount, int deliveryCount, IReadOnlyList<TimeSpan> intervals)
    {
        ArgumentNullException.ThrowIfNull(intervals);
        var requested = after is { } wait && wait > TimeSpan.Zero ? wait : (TimeSpan?)null;
        if (ordered)
        {
            var backoff = TimeSpan.FromSeconds(Math.Pow(2, Math.Clamp(deliveryCount, 0, 6)));
            var delay = requested ?? backoff;
            return new AbandonAfter(delay < MaxOrderedWait ? delay : MaxOrderedWait, reason);
        }

        var next = Math.Max(redeliveryCount, 0);
        return next < intervals.Count
            ? new ScheduleRedelivery(requested ?? intervals[next], next + 1, reason)
            : new DeadLetter(DeadLetterReasons.RetriesExhausted, Truncate(reason));
    }

    private static string Truncate(string text) => text.Length > MaxDescriptionLength ? text[..MaxDescriptionLength] : text;
}
