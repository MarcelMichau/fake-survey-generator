using Microsoft.Extensions.Configuration;
using FakeSurveyGenerator.Surveys.Contracts;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record ExternalIdTenant(string TenantId, string Subdomain, string ApiClientId, string UiClientId, string DocsClientId)
{
    public string Authority => $"https://{Subdomain}.ciamlogin.com/{TenantId}";

    public string Issuer => $"https://{TenantId}.ciamlogin.com/{TenantId}/v2.0";

    public string IdentifierUri => $"api://{ApiClientId}";

    public static ExternalIdTenant? From(IConfiguration configuration, EnvironmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(profile);
        string?[] values =
        [
            configuration["Parameters:external_id_tenant_id"],
            configuration["Parameters:external_id_subdomain"],
            configuration["Parameters:external_id_api_client_id"],
            configuration["Parameters:external_id_ui_client_id"],
            configuration["Parameters:external_id_docs_client_id"],
        ];
        if (!profile.IsAzure || values.All(string.IsNullOrWhiteSpace))
        {
            return null;
        }

        if (values.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("Set every Parameters:external_id_* value from scripts/external-id.cs, or none.");
        }

        return new ExternalIdTenant(values[0]!, values[1]!, values[2]!, values[3]!, values[4]!);
    }
}

internal static class CustomerIdentity
{
    public static IResourceBuilder<T> WithCustomerIdentity<T>(this IResourceBuilder<T> api, ExternalIdTenant tenant)
        where T : IResourceWithEnvironment
    {
        api.WithEnvironment("Authentication__Schemes__ExternalId__Authority", $"{tenant.Authority}/v2.0")
            .WithEnvironment("Authentication__Schemes__ExternalId__ValidIssuer", tenant.Issuer)
            .WithEnvironment("Authentication__Schemes__ExternalId__ValidAudiences__0", tenant.ApiClientId)
            .WithEnvironment("Api__Docs__OAuth__ClientId", tenant.DocsClientId)
            .WithEnvironment("Api__Docs__OAuth__ScopePrefix", tenant.IdentifierUri)
            .WithEnvironment("Api__Docs__OAuth__Authority", tenant.Authority)
            .WithEnvironment("Client__Identity__ClientId", tenant.UiClientId)
            .WithEnvironment("Client__Identity__Authority", tenant.Authority);
        string[] scopes = [SurveysPermissions.Read, SurveysPermissions.Write];
        for (var i = 0; i < scopes.Length; i++)
        {
            api.WithEnvironment($"Client__Identity__Scopes__{i}", $"{tenant.IdentifierUri}/{scopes[i]}");
        }

        return api;
    }
}
