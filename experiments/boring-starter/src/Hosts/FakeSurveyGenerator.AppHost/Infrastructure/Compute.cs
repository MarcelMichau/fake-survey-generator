using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Azure.AppContainers;
using Azure.Provisioning;
using Azure.Provisioning.AppConfiguration;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.KeyVault;
using Azure.Provisioning.ServiceBus;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform.Jobs;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record AppDependencies(
    IResourceBuilder<AzureSqlDatabaseResource> Database,
    IResourceBuilder<AzureServiceBusResource> ServiceBus,
    ConfigurationStores Configuration,
    Telemetry Telemetry,
    EntraRegistrations? Entra)
{
    public SurveyAnalysisModel? Analysis { get; init; }

    public ExternalIdTenant? ExternalId { get; init; }
}

internal static class Compute
{
    public static IResourceBuilder<AzureContainerAppEnvironmentResource>? AddContainerAppsEnvironment(
        this IDistributedApplicationBuilder builder, EnvironmentProfile profile, Network? network, Telemetry telemetry)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(telemetry);
        if (network is null)
        {
            return null;
        }

        var environment = builder.AddAzureContainerAppEnvironment("aca-env")
            .WithDelegatedSubnet(network.ContainerApps)
            .WithDashboard(false)
            .ConfigureInfrastructure(infra =>
                infra.GetProvisionableResources().OfType<ContainerAppManagedEnvironment>().Single().IsZoneRedundant = profile.ZoneRedundant);

        if (telemetry.Logs is not null)
        {
            environment.WithAzureLogAnalyticsWorkspace(telemetry.Logs);
        }

        if (profile.InternalEnvironment)
        {
            environment.WithInternalLoadBalancer(network.VirtualNetwork);
        }

        return environment;
    }

    public static void AddCompute(this IDistributedApplicationBuilder builder, EnvironmentProfile profile, AppDependencies dependencies)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(dependencies);
        var (database, serviceBus, configuration, telemetry, entra) = dependencies;

        var sharedSettings = SharedSettings.For(builder.Configuration, profile.AppEnvironment);

        var migrations = builder.AddDotnetProject("migrations", "../FakeSurveyGenerator.MigrationService/FakeSurveyGenerator.MigrationService.csproj")
            .WithEnvironment("DOTNET_ENVIRONMENT", profile.AppEnvironment)
            .WithSharedSettings(sharedSettings)
            .WithReference(database)
            .WaitFor(database);

        var api = builder.AddDotnetProject(Identity.ApiName, "../FakeSurveyGenerator.Api/FakeSurveyGenerator.Api.csproj")
            .WithEnvironment("ASPNETCORE_ENVIRONMENT", profile.AppEnvironment)
            .WithSharedSettings(sharedSettings)
            .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")
            .WithExternalHttpEndpoints()
            .WithHttpProbe(ProbeType.Liveness, "/health/live")
            .WithHttpProbe(ProbeType.Readiness, "/health/ready")
            .WaitForCompletion(migrations);

        var worker = builder.AddDotnetProject("worker", "../FakeSurveyGenerator.Worker/FakeSurveyGenerator.Worker.csproj")
            .WithEnvironment("DOTNET_ENVIRONMENT", profile.AppEnvironment)
            .WithSharedSettings(sharedSettings)
            .WithReference(serviceBus)
            .WaitFor(serviceBus)
            .WaitForCompletion(migrations);

        var jobs = PlatformJobs.Compose(ModuleCatalog.All).Values.Select(job => job.Description);
        var smokeTest = builder.AddDotnetProject(PlatformJobs.Smoke.Name, "../FakeSurveyGenerator.Worker/FakeSurveyGenerator.Worker.csproj")
            .WithArgs("job", PlatformJobs.Smoke.Name)
            .WithEnvironment("DOTNET_ENVIRONMENT", profile.AppEnvironment)
            .WithSharedSettings(sharedSettings);

        var ui = builder.AddViteApp("ui", "../../client/ui")
            .WithDockerfileBaseImage(buildImage: "--platform=$BUILDPLATFORM node:24-slim");
        if (builder.ExecutionContext.IsPublishMode)
        {
            ui.Resource.Annotations.OfType<DockerfileBuilderCallbackAnnotation>().Single().AddCallback(context =>
            {
                context.Builder.From("scratch").CopyFrom("0", "/app/dist", "/app/dist");
                return Task.CompletedTask;
            });
        }

        if (!profile.IsAzure)
        {
            api.WithReference(database);
            worker.WithReference(database);
            smokeTest.WithReference(api).WaitFor(api).WithExplicitStart();
            ui.WithReference(api)
                .WaitFor(api)
                .WithHttpHealthCheck();
            builder.AddJobs(jobs, profile, dependencies, migrations, sharedSettings);
            return;
        }

        var apiIdentity = builder.AddAzureUserAssignedIdentity("api-identity");
        var workerIdentity = builder.AddAzureUserAssignedIdentity("worker-identity");
        var migrationsIdentity = builder.AddAzureUserAssignedIdentity("migrations-identity");

        migrations.WithAzureUserAssignedIdentity(migrationsIdentity)
            .WithTelemetryPublisher(telemetry, migrationsIdentity)
            .PublishAsMigrationJob();

        api.WithAzureUserAssignedIdentity(apiIdentity)
            .WithTelemetryPublisher(telemetry, apiIdentity)
            .WithRuntimeDatabase(database)
            .WithReadOnlyConfiguration(configuration)
            .WithScale(profile.ApiMinReplicas, profile.ApiMaxReplicas)
            .PublishWithContainerFiles(ui, "wwwroot");

        if (dependencies.Analysis is { } analysis)
        {
            api.WithRoleAssignments(analysis.Foundry, CognitiveServicesBuiltInRole.CognitiveServicesUser)
                .WithEnvironment("SurveyAnalysis__Endpoint", analysis.Foundry.Resource.AIFoundryApiEndpoint)
                .WithEnvironment("SurveyAnalysis__Deployment", Analysis.DeploymentName);
        }

        worker.WithAzureUserAssignedIdentity(workerIdentity)
            .WithTelemetryPublisher(telemetry, workerIdentity)
            .WithRuntimeDatabase(database)
            .WithReadOnlyConfiguration(configuration)
            .WithRoleAssignments(serviceBus, ServiceBusBuiltInRole.AzureServiceBusDataSender, ServiceBusBuiltInRole.AzureServiceBusDataReceiver)
            .WithEnvironment("Messaging__ActorId", workerIdentity.Resource.PrincipalId)
            .WithScale(profile.WorkerMinReplicas, profile.WorkerMaxReplicas)
            .WithServiceBusScaleRules(serviceBus, workerIdentity, profile.MessagesPerReplica);

        var smokeTestIdentity = builder.AddAzureUserAssignedIdentity($"{PlatformJobs.Smoke.Name}-identity");
        smokeTest.WithAzureUserAssignedIdentity(smokeTestIdentity)
            .WithTelemetryPublisher(telemetry, smokeTestIdentity)
            .WithEnvironment("Smoke__ApiBaseAddress", $"http://{api.Resource.Name}")
            .PublishAsScheduledAzureContainerAppJob(PlatformJobs.Smoke.Schedule!, (_, job) =>
            {
                job.Configuration.ReplicaTimeout = 600;
                job.Configuration.ReplicaRetryLimit = 0;
            });


        List<DatabasePrincipal> principals =
        [
            new(apiIdentity, AppRuntimeRole.Name),
            new(workerIdentity, AppRuntimeRole.Name),
            .. builder.AddJobs(jobs, profile, dependencies, migrations, sharedSettings),
        ];
        for (var i = 0; i < principals.Count; i++)
        {
            migrations.WithEnvironment($"Database__AppPrincipals__{i}__Name", principals[i].Identity.Resource.PrincipalName)
                .WithEnvironment($"Database__AppPrincipals__{i}__ClientId", principals[i].Identity.Resource.ClientId)
                .WithEnvironment($"Database__AppPrincipals__{i}__Role", principals[i].Role);
        }

        if (entra is not null)
        {
            var registration = entra.Entra;
            api.WithEnvironment("AzureAd__Instance", "https://login.microsoftonline.com/")
                .WithEnvironment("AzureAd__TenantId", registration.GetOutput("tenantId"))
                .WithEnvironment("AzureAd__ClientId", registration.GetOutput("apiClientId"))
                .WithEnvironment("AzureAd__Audience", registration.GetOutput("audience"));

            if (dependencies.ExternalId is { } externalId)
            {
                api.WithCustomerIdentity(externalId);
            }
            else if (profile.DocsClient)
            {
                string[] scopes = [SurveysPermissions.Read, SurveysPermissions.Write];
                api.WithEnvironment("Api__Docs__OAuth__ClientId", registration.GetOutput("docsClientId"))
                    .WithEnvironment("Api__Docs__OAuth__ScopePrefix", registration.GetOutput("identifierUri"))
                    .WithEnvironment("Client__Identity__ClientId", registration.GetOutput("uiClientId"))
                    .WithEnvironment("Client__Identity__Authority", ReferenceExpression.Create($"https://login.microsoftonline.com/{registration.GetOutput("tenantId")}"));
                for (var i = 0; i < scopes.Length; i++)
                {
                    api.WithEnvironment($"Client__Identity__Scopes__{i}", ReferenceExpression.Create($"{registration.GetOutput("identifierUri")}/{scopes[i]}"));
                }
            }
        }

        if (!profile.InternalEnvironment)
        {
            api.WithIngressAllowList(builder.AddParameterFromConfiguration("dev-allowed-ips", "Parameters:dev_allowed_ips"));
        }

        builder.AddRunMigrationsStep(migrations.Resource, [api.Resource, worker.Resource]);
    }

    internal static IResourceBuilder<T> WithSharedSettings<T>(this IResourceBuilder<T> app, IReadOnlyList<KeyValuePair<string, string>> settings)
        where T : IResourceWithEnvironment
    {
        foreach (var (key, value) in settings)
        {
            app.WithEnvironment(SharedSettings.EnvironmentVariableName(key), value);
        }

        return app;
    }

    private static IResourceBuilder<DotnetProjectResource> WithRuntimeDatabase(
        this IResourceBuilder<DotnetProjectResource> app, IResourceBuilder<AzureSqlDatabaseResource> database) =>
        app.PublishAsAzureContainerApp((infra, containerApp) =>
        {
            containerApp.Template.Containers.Single().Value!.Env.Add(new ContainerAppEnvironmentVariable
            {
                Name = $"ConnectionStrings__{database.Resource.Name}",
                Value = database.Resource.ConnectionStringExpression.AsProvisioningParameter(infra, "appDatabase"),
            });
        });

    private static IResourceBuilder<T> WithReadOnlyConfiguration<T>(this IResourceBuilder<T> app, ConfigurationStores stores)
        where T : IResourceWithEnvironment
    {
        if (stores.AppConfiguration is { } appConfiguration)
        {
            app.WithReference(appConfiguration)
                .WithRoleAssignments(appConfiguration, AppConfigurationBuiltInRole.AppConfigurationDataReader);
        }

        if (stores.KeyVault is { } keyVault)
        {
            app.WithReference(keyVault)
                .WithRoleAssignments(keyVault, KeyVaultBuiltInRole.KeyVaultSecretsUser);
        }

        return app;
    }

    private static IResourceBuilder<DotnetProjectResource> WithScale(this IResourceBuilder<DotnetProjectResource> app, int minReplicas, int maxReplicas) =>
        app.PublishAsAzureContainerApp((_, containerApp) =>
        {
            containerApp.Template.Scale.MinReplicas = minReplicas;
            containerApp.Template.Scale.MaxReplicas = maxReplicas;
        });

    private static void WithServiceBusScaleRules(
        this IResourceBuilder<DotnetProjectResource> worker,
        IResourceBuilder<AzureServiceBusResource> serviceBus,
        IResourceBuilder<AzureUserAssignedIdentityResource> identity,
        int messagesPerReplica) =>
        worker.PublishAsAzureContainerApp((infra, containerApp) =>
        {
            var namespaceName = serviceBus.Resource.NameOutputReference.AsProvisioningParameter(infra);
            var identityId = identity.Resource.Id.AsProvisioningParameter(infra);
            foreach (var subscription in ModuleCatalog.Messaging.Modules.SelectMany(module => module.Subscriptions))
            {
                containerApp.Template.Scale.Rules.Add(new ContainerAppScaleRule
                {
                    Name = $"sb-{subscription.Topic}-{subscription.Name}",
                    Custom = new ContainerAppCustomScaleRule
                    {
                        CustomScaleRuleType = "azure-servicebus",
                        Metadata =
                        {
                            ["namespace"] = namespaceName,
                            ["topicName"] = subscription.Topic,
                            ["subscriptionName"] = subscription.Name,
                            ["messageCount"] = messagesPerReplica.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        },
                        Identity = identityId,
                    },
                });
            }
        });

    private static void WithIngressAllowList(this IResourceBuilder<DotnetProjectResource> app, IResourceBuilder<ParameterResource> allowedIps) =>
        app.PublishAsAzureContainerApp((infra, containerApp) =>
        {
            var ips = allowedIps.AsProvisioningParameter(infra).BicepIdentifier;
            var entries = $"split({ips}, ',')";
            var rules = new IdentifierExpression(
                $"map(range(0, length({entries})), i => {{ name: 'allow-${{i}}', ipAddressRange: trim({entries}[i]), action: 'Allow' }})");
            containerApp.Configuration.Ingress.IPSecurityRestrictions =
                BicepList<ContainerAppIPSecurityRestrictionRule>.FromExpression(_ => new ContainerAppIPSecurityRestrictionRule(), rules);
        });
}
