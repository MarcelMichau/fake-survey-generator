using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Pipelines;
using Azure;
using Azure.Provisioning.AppContainers;
using Azure.ResourceManager;
using Azure.ResourceManager.AppContainers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal static partial class Migrations
{
    private const string StepName = "run-migrations";

    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(10);

    public static void PublishAsMigrationJob(this IResourceBuilder<DotnetProjectResource> migrations) =>
        migrations.PublishAsAzureContainerAppJob((_, job) =>
        {
            job.Configuration.TriggerType = ContainerAppJobTriggerType.Manual;
            job.Configuration.ReplicaTimeout = 1800;
            job.Configuration.ReplicaRetryLimit = 0;
        });

    public static void AddRunMigrationsStep(this IDistributedApplicationBuilder builder, IResource migrations, IEnumerable<IResource> apps)
    {
        builder.Pipeline.AddStep(
            StepName,
            context => RunAsync(context, migrations.Name),
            dependsOn: new[] { ContainerAppStep(migrations) },
            requiredBy: apps.Select(ContainerAppStep).ToArray());
    }

    private static string ContainerAppStep(IResource resource) => $"provision-{resource.Name}-containerapp";

    private static async Task RunAsync(PipelineStepContext context, string jobName)
    {
        var configuration = context.Services.GetRequiredService<IConfiguration>();
        var subscription = configuration["Azure:SubscriptionId"] ?? throw new InvalidOperationException("Azure:SubscriptionId is not set.");
        var resourceGroup = configuration["Azure:ResourceGroup"] ?? throw new InvalidOperationException("Azure:ResourceGroup is not set.");
        var credential = context.Services.GetRequiredService<ITokenCredentialProvider>().TokenCredential;

        var arm = new ArmClient(credential, subscription);
        var job = arm.GetContainerAppJobResource(ContainerAppJobResource.CreateResourceIdentifier(subscription, resourceGroup, jobName));
        var started = await job.StartAsync(WaitUntil.Completed, cancellationToken: context.CancellationToken);
        var execution = started.Value.Name;
        LogStarted(context.Logger, execution);

        while (true)
        {
            await Task.Delay(s_pollInterval, context.CancellationToken);
            var status = (await job.GetContainerAppJobExecutionAsync(execution, context.CancellationToken)).Value.Data.Status?.ToString();
            switch (status)
            {
                case "Succeeded":
                    LogSucceeded(context.Logger, execution);
                    return;
                case "Failed" or "Stopped" or "Degraded":
                    throw new InvalidOperationException(
                        $"Migration job execution {execution} ended with status {status}; the rollout stops here and the previous revisions keep serving.");
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Started migration job execution {Execution}.")]
    private static partial void LogStarted(ILogger logger, string execution);

    [LoggerMessage(Level = LogLevel.Information, Message = "Migration job execution {Execution} succeeded.")]
    private static partial void LogSucceeded(ILogger logger, string execution);
}
