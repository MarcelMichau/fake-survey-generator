using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Messaging;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    public string? ActorId { get; set; }

    [Range(typeof(TimeSpan), "00:00:00.010", "00:01:00")]
    public TimeSpan RelayPollInterval { get; set; } = TimeSpan.FromSeconds(1);

    [Range(1, 1000)]
    public int RelayBatchSize { get; set; } = 100;

    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan RelayLockWait { get; set; } = TimeSpan.FromSeconds(10);

    [Range(1, 100)]
    public int MaxConcurrency { get; set; } = 8;

    public static IReadOnlyList<TimeSpan> DefaultRedeliveryIntervals { get; } =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    [SuppressMessage("Performance", "CA1819", Justification = "Bound from configuration as a list of TimeSpans.")]
    public TimeSpan[]? RedeliveryIntervals { get; set; }

    internal IReadOnlyList<TimeSpan> Redeliveries => RedeliveryIntervals is { Length: > 0 } intervals ? intervals : DefaultRedeliveryIntervals;
}

[OptionsValidator]
internal sealed partial class MessagingOptionsAttributeValidator : IValidateOptions<MessagingOptions>;

internal sealed class MessagingOptionsValidator : IValidateOptions<MessagingOptions>
{
    private static readonly MessagingOptionsAttributeValidator s_attributes = new();

    public ValidateOptionsResult Validate(string? name, MessagingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = s_attributes.Validate(name, options);
        if (result.Failed || options.RedeliveryIntervals is not { } intervals)
        {
            return result;
        }

        if (intervals.Length is < 1 or > 10)
        {
            return ValidateOptionsResult.Fail($"{MessagingOptions.SectionName}:{nameof(MessagingOptions.RedeliveryIntervals)} needs 1 to 10 entries; it has {intervals.Length}.");
        }

        var outOfRange = intervals.Where(interval => interval < TimeSpan.FromSeconds(1) || interval > TimeSpan.FromDays(1)).ToArray();
        return outOfRange.Length == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{MessagingOptions.SectionName}:{nameof(MessagingOptions.RedeliveryIntervals)} entries must be from 1 second to 1 day: {string.Join(", ", outOfRange)}.");
    }
}
