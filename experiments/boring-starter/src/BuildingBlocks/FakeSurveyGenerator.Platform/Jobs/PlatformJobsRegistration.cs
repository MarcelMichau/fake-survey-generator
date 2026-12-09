using System.ComponentModel.DataAnnotations;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Jobs;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Platform.Idempotency;
using FakeSurveyGenerator.Platform.Persistence;

namespace FakeSurveyGenerator.Platform.Jobs;

internal static class PlatformJobsRegistration
{
    public static void AddAuditRetention(IHostApplicationBuilder builder)
    {
        AddJobDatabase(builder);
        builder.Services.AddOptions<AuditOptions>().BindConfiguration(AuditOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<AuditOptions>, AuditOptionsValidator>();
    }

    public static void AddAuditErase(IHostApplicationBuilder builder)
    {
        AddJobDatabase(builder);
        builder.Services.AddOptions<AuditEraseOptions>().BindConfiguration(AuditEraseOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<AuditEraseOptions>, AuditEraseOptionsValidator>();
    }

    public static void AddDeadLetterReplay(IHostApplicationBuilder builder)
    {
        builder.AddAzureServiceBusClient("messaging");
        builder.Services.AddOptions<DeadLetterReplayOptions>().BindConfiguration(DeadLetterReplayOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<DeadLetterReplayOptions>, DeadLetterReplayOptionsValidator>();
        builder.Services.AddSingleton<DeadLetterReplay>();
    }

    public static void AddJobDatabase(IHostApplicationBuilder builder)
    {
        builder.Services.AddCurrentActor();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped(_ => new SqlConnection(builder.Configuration.GetConnectionString(ModuleDatabase.ConnectionName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{ModuleDatabase.ConnectionName} is not set.")));
    }
}

internal sealed partial class HousekeepingJob(SqlConnection connection, TimeProvider clock, ILogger<HousekeepingJob> logger) : IJob
{
    private const int BatchSize = 1000;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await connection.OpenAsync(cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var (schema, count) in await OutboxCleanup.DeleteSentAsync(connection, now, BatchSize, cancellationToken))
        {
            LogOutbox(logger, count, schema);
        }

        var expired = await IdempotencyCleanup.DeleteExpiredAsync(connection, now, BatchSize, cancellationToken);
        LogIdempotency(logger, expired);
        return 0;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} sent outbox row(s) from {Schema}.")]
    private static partial void LogOutbox(ILogger logger, long count, string schema);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired idempotency record(s).")]
    private static partial void LogIdempotency(ILogger logger, long count);
}

internal sealed class AuditOptions
{
    public const string SectionName = "Audit";

    [Range(1, 36_500)]
    public int RetentionDays { get; set; } = 90;
}

[OptionsValidator]
internal sealed partial class AuditOptionsValidator : IValidateOptions<AuditOptions>;

internal sealed partial class AuditRetentionJob(SqlConnection connection, IOptions<AuditOptions> options, TimeProvider clock, ILogger<AuditRetentionJob> logger) : IJob
{
    private const int BatchSize = 500;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await connection.OpenAsync(cancellationToken);
        var cutoff = clock.GetUtcNow().AddDays(-options.Value.RetentionDays);
        foreach (var (schema, count) in await AuditMaintenance.DeleteExpiredAsync(connection, cutoff, BatchSize, cancellationToken))
        {
            LogDeleted(logger, count, schema, options.Value.RetentionDays);
        }

        return 0;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} audit entr(ies) older than {Days} days from {Schema}.")]
    private static partial void LogDeleted(ILogger logger, long count, string schema, int days);
}

internal sealed class AuditEraseOptions
{
    public const string SectionName = "AuditErase";

    public static IDictionary<string, string> SwitchMappings { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["--actor"] = $"{SectionName}:{nameof(ActorId)}",
    };

    [Required]
    public string? ActorId { get; set; }
}

[OptionsValidator]
internal sealed partial class AuditEraseOptionsValidator : IValidateOptions<AuditEraseOptions>;

internal sealed partial class AuditEraseJob(SqlConnection connection, IOptions<AuditEraseOptions> options, ILogger<AuditEraseJob> logger) : IJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await connection.OpenAsync(cancellationToken);
        foreach (var (schema, count) in await AuditMaintenance.EraseActorAsync(connection, options.Value.ActorId!, cancellationToken))
        {
            LogErased(logger, count, schema);
        }

        return 0;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pseudonymised {Count} actor value(s) in {Schema}.")]
    private static partial void LogErased(ILogger logger, long count, string schema);
}

internal sealed class DeadLetterReplayJob(DeadLetterReplay replay) : IJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await replay.RunAsync(cancellationToken);
        return 0;
    }
}
