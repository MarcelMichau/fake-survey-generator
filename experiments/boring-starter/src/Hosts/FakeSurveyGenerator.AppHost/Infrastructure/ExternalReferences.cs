using Aspire.Hosting.Dotnet;
using Azure.Provisioning.KeyVault;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed class ExternalReferences(IDistributedApplicationBuilder builder, ConfigurationStores stores)
{
    private readonly Dictionary<string, (IResourceBuilder<ExternalServiceResource> Resource, ExternalHttpService Definition)> _services =
        ExternalServices.Compose(ModuleCatalog.All).ToDictionary(service => service.Name, service =>
        {
            var origin = ExternalServices.Origin(service.Name, builder.Configuration[$"ExternalServices:{service.Name}:Url"]);
            return (builder.AddExternalService(service.Name, origin), service);
        }, StringComparer.Ordinal);

    public void AttachApps(IResourceBuilder<DotnetProjectResource> api, IResourceBuilder<DotnetProjectResource> worker)
    {
        Attach(api, _services.Values.Where(entry => entry.Definition.UseInApi).Select(entry => entry.Definition.Name));
        Attach(worker, _services.Values.Where(entry => entry.Definition.UseInWorker).Select(entry => entry.Definition.Name));
    }

    public void Attach(IResourceBuilder<DotnetProjectResource> app, IEnumerable<string> names)
    {
        var requiresSecrets = false;
        foreach (var name in names.Distinct(StringComparer.Ordinal))
        {
            var (resource, definition) = _services[name];
            app.WithReference(resource);
            requiresSecrets |= definition.RequiresSecrets;
        }

        if (requiresSecrets)
        {
            app.WithEnvironment("ExternalSecrets__Enabled", "true");
            if (stores.KeyVault is { } vault)
            {
                app.WithReference(vault).WithRoleAssignments(vault, KeyVaultBuiltInRole.KeyVaultSecretsUser);
            }
        }
    }
}
