namespace FakeSurveyGenerator.Messaging;

public sealed class RelayBackoff(TimeSpan pollInterval)
{
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(1);

    private int _failures;

    public TimeSpan NextDelay()
    {
        var delay = pollInterval * Math.Pow(2, Math.Min(_failures, 16));
        _failures++;
        return delay < MaxDelay ? delay : MaxDelay;
    }

    public void Reset() => _failures = 0;
}
