using System.Collections.ObjectModel;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace FakeSurveyGenerator.Platform.Jobs;

public sealed record WorkerJob(JobDescription Description, string? ModuleName);

public static class PlatformJobs
{
    public static JobDescription Smoke { get; } = JobDescription.For<SmokeTest>(
        "smoke-test", "*/5 * * * *", JobAccess.None, SmokeTestRegistration.Configure,
        provider => provider.GetRequiredService<SmokeTest>());

    private static readonly JobDescription[] s_builtInJobs =
    [
        Smoke,
        JobDescription.For<HousekeepingJob>("housekeeping", "0 2 * * *", JobAccess.Database, PlatformJobsRegistration.AddJobDatabase),
        JobDescription.For<AuditRetentionJob>("audit-retention", "30 2 * * *", JobAccess.AuditRetention, PlatformJobsRegistration.AddAuditRetention),
        JobDescription.For<AuditEraseJob>("audit-erase", null, JobAccess.AuditErase, PlatformJobsRegistration.AddAuditErase),
        JobDescription.For<DeadLetterReplayJob>("dlq-replay", null, JobAccess.ServiceBus, PlatformJobsRegistration.AddDeadLetterReplay),
    ];

    public static IDictionary<string, string> SwitchMappings { get; } =
        DeadLetterReplayOptions.SwitchMappings.Concat(AuditEraseOptions.SwitchMappings).ToDictionary(StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, WorkerJob> Compose(IEnumerable<IModule> modules)
    {
        var jobs = new Dictionary<string, WorkerJob>(StringComparer.Ordinal);
        foreach (var description in s_builtInJobs)
        {
            Add(description, moduleName: null);
        }

        foreach (var module in modules)
        {
            foreach (var description in module.Jobs)
            {
                Add(description, module.Name);
            }
        }

        return new ReadOnlyDictionary<string, WorkerJob>(jobs);

        void Add(JobDescription description, string? moduleName)
        {
            if (jobs.TryGetValue(description.Name, out var existing))
            {
                throw new InvalidOperationException(
                    $"Duplicate Worker job '{description.Name}' declared by '{existing.ModuleName ?? "platform"}' and '{moduleName ?? "platform"}'.");
            }

            jobs.Add(description.Name, new WorkerJob(description, moduleName));
        }
    }
}
