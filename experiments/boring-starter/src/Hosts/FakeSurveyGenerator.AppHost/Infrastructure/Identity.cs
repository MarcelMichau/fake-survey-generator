using System.Text.Json;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.AppContainers;
using FakeSurveyGenerator.Modules;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record EntraRegistrations(IResourceBuilder<AzureBicepResource> Entra, IResourceBuilder<AzureBicepResource>? PreAuthorization);

internal static class Identity
{
    private static readonly string s_applicationName = "FakeSurveyGenerator".ToLowerInvariant().Replace('.', '-');

    public const string ApiName = "api";

    public static EntraRegistrations? AddIdentity(
        this IDistributedApplicationBuilder builder, EnvironmentProfile profile, IResourceBuilder<AzureContainerAppEnvironmentResource>? containerApps, bool workforceSignIn = true)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.IsAzure || containerApps is null)
        {
            return null;
        }

        var environmentName = profile.Name.ToLowerInvariant();
        var permissions = JsonSerializer.Serialize(ModuleCatalog.Permissions.Select(permission =>
                    new { scope = permission, appRole = Modularity.Permissions.AppRoleFor(permission) }));

        var entra = builder.AddBicepTemplate("entra", "Infrastructure/Bicep/entra.bicep")
            .WithParameter("appName", s_applicationName)
            .WithParameter("environmentName", environmentName)
            .WithParameter("permissions", permissions);

        if (!profile.DocsClient || !workforceSignIn)
        {
            return new EntraRegistrations(entra, null);
        }

        entra.WithParameter("apiAppName", ApiName)
            .WithParameter("containerAppsDomain", containerApps.GetOutput("AZURE_CONTAINER_APPS_ENVIRONMENT_DEFAULT_DOMAIN"));

        var preAuthorization = builder.AddBicepTemplate("entra-preauth", "Infrastructure/Bicep/entra-preauth.bicep")
            .WithParameter("appName", s_applicationName)
            .WithParameter("environmentName", environmentName)
            .WithParameter("scopes", entra.GetOutput("scopes"))
            .WithParameter("docsClientId", entra.GetOutput("docsClientId"))
            .WithParameter("uiClientId", entra.GetOutput("uiClientId"));

        return new EntraRegistrations(entra, preAuthorization);
    }
}
