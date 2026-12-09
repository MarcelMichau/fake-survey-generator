using Aspire.Hosting.Azure;
using Azure.Provisioning.AppConfiguration;
using Azure.Provisioning.ApplicationInsights;
using Azure.Provisioning.Authorization;
using Azure.Provisioning.KeyVault;
using Azure.Provisioning.OperationalInsights;
using Azure.Provisioning.ServiceBus;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record Telemetry(
    IResourceBuilder<AzureLogAnalyticsWorkspaceResource>? Logs,
    IResourceBuilder<AzureApplicationInsightsResource>? Insights);

internal sealed record MonitoredResources(
    IResourceBuilder<AzureKeyVaultResource> KeyVault,
    IResourceBuilder<AzureAppConfigurationResource> AppConfiguration,
    IResourceBuilder<AzureServiceBusResource> ServiceBus,
    IResourceBuilder<AzureSqlServerResource> SqlServer,
    string SqlDatabaseName,
    string ApiName,
    string SmokeTestJobName);

internal static class Observability
{
    public static Telemetry AddObservability(this IDistributedApplicationBuilder builder, EnvironmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.IsAzure)
        {
            return new Telemetry(null, null);
        }

        var logs = builder.AddAzureLogAnalyticsWorkspace("logs")
            .ConfigureInfrastructure(infra =>
            {
                var workspace = infra.GetProvisionableResources().OfType<OperationalInsightsWorkspace>().Single();
                workspace.RetentionInDays = profile.LogRetentionDays;
                if (profile.LogDailyCapGb is { } cap)
                {
                    workspace.WorkspaceCapping = new OperationalInsightsWorkspaceCapping { DailyQuotaInGB = cap };
                }
            });

        var insights = builder.AddAzureApplicationInsights("insights")
            .WithLogAnalyticsWorkspace(logs)
            .ConfigureInfrastructure(infra =>
            {
                var component = infra.GetProvisionableResources().OfType<ApplicationInsightsComponent>().Single();
                component.RetentionInDays = profile.LogRetentionDays;
                component.IsDisableLocalAuth = true;
            });

        return new Telemetry(logs, insights);
    }

    public static IResourceBuilder<T> WithTelemetryPublisher<T>(
        this IResourceBuilder<T> app, Telemetry telemetry, IResourceBuilder<AzureUserAssignedIdentityResource> identity)
        where T : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(identity);
        if (telemetry.Insights is not { } insights)
        {
            return app;
        }

        app.WithReference(insights);
        insights.ConfigureInfrastructure(infra =>
        {
            var component = infra.GetProvisionableResources().OfType<ApplicationInsightsComponent>().Single();
            var name = Azure.Provisioning.Infrastructure.NormalizeBicepIdentifier(identity.Resource.Name);
            var principalId = identity.Resource.PrincipalId.AsProvisioningParameter(infra, $"{name}_principalId");
            infra.Add(component.CreateRoleAssignment(
                ApplicationInsightsBuiltInRole.MonitoringMetricsPublisher, RoleManagementPrincipalType.ServicePrincipal, principalId, name));
        });
        return app;
    }

    public static void AddMonitoring(this IDistributedApplicationBuilder builder, EnvironmentProfile profile, Telemetry telemetry, MonitoredResources resources)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(resources);
        if (telemetry is not { Logs: { } logs, Insights: { } insights })
        {
            return;
        }

        resources.KeyVault.WithAuditLogs<AzureKeyVaultResource, KeyVaultService>(telemetry, "audit", isGroup: true);
        resources.AppConfiguration.WithAuditLogs<AzureAppConfigurationResource, AppConfigurationStore>(telemetry, "Audit");   // AACAudit: flag and runtime-setting changes
        resources.ServiceBus.WithAuditLogs<AzureServiceBusResource, ServiceBusNamespace>(telemetry, "audit", isGroup: true);

        var environmentName = profile.Name.ToLowerInvariant();
        builder.AddBicepTemplate("monitoring", "Infrastructure/Bicep/monitoring.bicep")
            .WithParameter("environmentName", environmentName)
            .WithParameter("workspaceId", logs.GetOutput("logAnalyticsWorkspaceId"))
            .WithParameter("appInsightsId", insights.GetOutput("id"))
            .WithParameter("serviceBusName", resources.ServiceBus.GetOutput("name"))
            .WithParameter("sqlServerName", resources.SqlServer.GetOutput("name"))
            .WithParameter("sqlDatabaseName", resources.SqlDatabaseName)
            .WithParameter("apiRoleName", resources.ApiName)
            .WithParameter("smokeTestJobName", resources.SmokeTestJobName)
            .WithParameter("alertEmails", profile.AlertEmails)
            .WithParameter("alertWebhookUrl", profile.AlertWebhook)
            .WithParameter("ingestionThresholdMb", profile.IngestionAlertMb.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var dashboard = File.ReadAllText(Path.Combine(builder.AppHostDirectory, "Infrastructure", "Dashboards", "overview.json"));
        builder.AddBicepTemplate("dashboard", "Infrastructure/Bicep/dashboard.bicep")
            .WithParameter("environmentName", environmentName)
            .WithParameter("definition", dashboard)
            .WithParameter("appInsightsId", insights.GetOutput("id"))
            .WithParameter("workspaceId", logs.GetOutput("logAnalyticsWorkspaceId"))
            .WithParameter("serviceBusName", resources.ServiceBus.GetOutput("name"))
            .WithParameter("sqlServerName", resources.SqlServer.GetOutput("name"))
            .WithParameter("sqlDatabaseName", resources.SqlDatabaseName);
    }
}
