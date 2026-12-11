using System.Text.Json;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Azure.AppContainers;
using Microsoft.Extensions.Configuration;
using FakeSurveyGenerator.Modules;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record EntraRegistrations(IResourceBuilder<AzureBicepResource> Entra, IResourceBuilder<AzureBicepResource>? PreAuthorization);

internal sealed class PreAuthorizedClient
{
    public string AppId { get; set; } = "";

    public string[] Scopes { get; set; } = [];
}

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
        var userRoles = JsonSerializer.Serialize(ModuleCatalog.UserRoles);

        var entra = builder.AddBicepTemplate("entra", "Infrastructure/Bicep/entra.bicep")
            .WithParameter("appName", s_applicationName)
            .WithParameter("environmentName", environmentName)
            .WithParameter("permissions", permissions)
            .WithParameter("userRoles", userRoles);

        var clients = PreAuthorizedClients(builder.Configuration.GetSection($"Entra:Environments:{profile.Name}:PreAuthorizedClients"));
        if (profile.DocsClient && workforceSignIn)
        {
            entra.WithParameter("apiAppName", ApiName)
                .WithParameter("containerAppsDomain", containerApps.GetOutput("AZURE_CONTAINER_APPS_ENVIRONMENT_DEFAULT_DOMAIN"));
        }
        else if (clients.Count == 0)
        {
            return new EntraRegistrations(entra, null);
        }

        var preAuthorization = builder.AddBicepTemplate("entra-preauth", "Infrastructure/Bicep/entra-preauth.bicep")
            .WithParameter("appName", s_applicationName)
            .WithParameter("environmentName", environmentName)
            .WithParameter("scopes", entra.GetOutput("scopes"))
            .WithParameter("docsClientId", entra.GetOutput("docsClientId"))
            .WithParameter("uiClientId", entra.GetOutput("uiClientId"))
            .WithParameter("clients", JsonSerializer.Serialize(clients.Select(client => new { appId = client.AppId, scopes = client.Scopes })));

        return new EntraRegistrations(entra, preAuthorization);
    }

    private static List<PreAuthorizedClient> PreAuthorizedClients(IConfigurationSection section)
    {
        var clients = section.Get<List<PreAuthorizedClient>>() ?? [];
        var permissions = ModuleCatalog.Permissions.ToHashSet(StringComparer.Ordinal);
        foreach (var client in clients)
        {
            if (!Guid.TryParse(client.AppId, out _))
            {
                throw new InvalidOperationException($"{section.Path} has an entry whose AppId '{client.AppId}' isn't an application (client) ID.");
            }

            if (client.Scopes.Length == 0 || !client.Scopes.All(permissions.Contains))
            {
                throw new InvalidOperationException(
                    $"{section.Path} entry {client.AppId} needs scopes from the modules' permissions ({string.Join(", ", permissions.Order(StringComparer.Ordinal))}); got '{string.Join(", ", client.Scopes)}'.");
            }
        }

        return clients;
    }
}
