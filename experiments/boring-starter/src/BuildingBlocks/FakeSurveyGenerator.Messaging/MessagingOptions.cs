using System.ComponentModel.DataAnnotations;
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
}

[OptionsValidator]
internal sealed partial class MessagingOptionsValidator : IValidateOptions<MessagingOptions>;
