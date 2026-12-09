using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Azure.Provisioning.AppConfiguration;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.ServiceBus;
using FakeSurveyGenerator.Modularity.Jobs;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Platform.Jobs;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record DatabasePrincipal(IResourceBuilder<AzureUserAssignedIdentityResource> Identity, string Role);

internal static class Jobs
{
    /// <summary>The longest any job may run before Container Apps stops it (30 minutes).</summary>
    private const int ReplicaTimeoutSeconds = 1800;

    public static IReadOnlyList<DatabasePrincipal> AddJobs(
        this IDistributedApplicationBuilder builder, IEnumerable<JobDescription> descriptions, EnvironmentProfile profile, AppDependencies dependencies, IResourceBuilder<DotnetProjectResource> migrations,
        IReadOnlyList<KeyValuePair<string, string>> sharedSettings)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(dependencies);
        var principals = new List<DatabasePrincipal>();

        foreach (var description in descriptions.Where(description => description != PlatformJobs.Smoke))
        {
            var job = builder.AddDotnetProject(description.Name, "../FakeSurveyGenerator.Worker/FakeSurveyGenerator.Worker.csproj")
                .WithArgs("job", description.Name)
                .WithEnvironment("DOTNET_ENVIRONMENT", profile.AppEnvironment)
                .WithSharedSettings(sharedSettings);
            var usesDatabase = (description.Access & (JobAccess.Database | JobAccess.AuditRetention | JobAccess.AuditErase)) != 0;
            var usesServiceBus = description.Access.HasFlag(JobAccess.ServiceBus);

            if (!profile.IsAzure)
            {
                if (usesDatabase)
                {
                    job.WithReference(dependencies.Database).WaitForCompletion(migrations);
                }

                if (usesServiceBus)
                {
                    job.WithReference(dependencies.ServiceBus).WaitFor(dependencies.ServiceBus);
                }

                job.WithExplicitStart();
                continue;
            }

            var identity = builder.AddAzureUserAssignedIdentity($"{description.Name}-identity");
            job.WithAzureUserAssignedIdentity(identity)
                .WithTelemetryPublisher(dependencies.Telemetry, identity);

            if (dependencies.Configuration.AppConfiguration is { } appConfiguration)
            {
                job.WithReference(appConfiguration)
                    .WithRoleAssignments(appConfiguration, AppConfigurationBuiltInRole.AppConfigurationDataReader);
            }

            if (usesServiceBus)
            {
                job.WithReference(dependencies.ServiceBus)
                    .WithRoleAssignments(dependencies.ServiceBus, ServiceBusBuiltInRole.AzureServiceBusDataSender, ServiceBusBuiltInRole.AzureServiceBusDataReceiver);
            }

            if (usesDatabase)
            {
                principals.Add(new DatabasePrincipal(identity, description.Access switch
                {
                    JobAccess.AuditRetention => AppRuntimeRole.AuditRetention,
                    JobAccess.AuditErase => AppRuntimeRole.AuditErase,
                    _ => AppRuntimeRole.Name,
                }));
            }

            var database = usesDatabase ? dependencies.Database : null;
            if (description.Schedule is { } schedule)
            {
                job.PublishAsScheduledAzureContainerAppJob(schedule, (infra, containerAppJob) => Configure(infra, containerAppJob, database));
            }
            else
            {
                job.PublishAsAzureContainerAppJob((infra, containerAppJob) =>
                {
                    containerAppJob.Configuration.TriggerType = ContainerAppJobTriggerType.Manual;
                    Configure(infra, containerAppJob, database);
                });
            }
        }

        return principals;
    }

    private static void Configure(AzureResourceInfrastructure infra, ContainerAppJob job, IResourceBuilder<AzureSqlDatabaseResource>? database)
    {
        job.Configuration.ReplicaTimeout = ReplicaTimeoutSeconds;
        job.Configuration.ReplicaRetryLimit = 0;
        if (database is not null)
        {
            job.Template.Containers.Single().Value!.Env.Add(new ContainerAppEnvironmentVariable
            {
                Name = $"ConnectionStrings__{database.Resource.Name}",
                Value = database.Resource.ConnectionStringExpression.AsProvisioningParameter(infra, "appDatabase"),
            });
        }
    }
}
