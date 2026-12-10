using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.AppHost;
using FakeSurveyGenerator.AppHost.Infrastructure;

var builder = DistributedApplication.CreateBuilder(args);
var profile = EnvironmentProfile.From(builder.Environment, builder.Configuration);

var network = builder.AddNetworking(profile);
var telemetry = builder.AddObservability(profile);
var containerApps = builder.AddContainerAppsEnvironment(profile, network, telemetry);
var externalId = ExternalIdTenant.From(builder.Configuration, profile);
var entra = builder.AddIdentity(profile, containerApps, workforceSignIn: externalId is null);
var database = builder.AddData(profile, network);
var serviceBus = builder.AddMessaging(profile, network, ModuleCatalog.Messaging);
var configuration = builder.AddConfiguration(profile, network);

var analysis = builder.AddSurveyAnalysis(profile);

builder.AddCompute(profile, new AppDependencies(database, serviceBus, configuration, telemetry, entra)
{
    Analysis = analysis,
    ExternalId = externalId,
});

if (configuration is { AppConfiguration: { } appConfiguration, KeyVault: { } keyVault })
{
    builder.AddMonitoring(profile, telemetry, new MonitoredResources(
        keyVault, appConfiguration, serviceBus, builder.CreateResourceBuilder(database.Resource.Parent),
        database.Resource.DatabaseName, Identity.ApiName, FakeSurveyGenerator.Platform.Jobs.PlatformJobs.Smoke.Name));
}

builder.Build().Run();
