using Aspire.Hosting.Azure;
using Azure.Provisioning.AppConfiguration;
using Azure.Provisioning.KeyVault;

using Microsoft.Extensions.Hosting;

namespace FakeSurveyGenerator.AppHost.Infrastructure;

internal sealed record ConfigurationStores(
    IResourceBuilder<AzureAppConfigurationResource>? AppConfiguration,
    IResourceBuilder<AzureKeyVaultResource>? KeyVault);

internal static class Configuration
{
    private const string AppConfigurationName = AppConfiguration.ConnectionName;

    public static ConfigurationStores AddConfiguration(this IDistributedApplicationBuilder builder, EnvironmentProfile profile, Network? network)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (network is null)
        {
            return new ConfigurationStores(null, null);
        }

        var appConfiguration = builder.AddAzureAppConfiguration(AppConfigurationName)
            .ConfigureInfrastructure(infra =>
            {
                var store = infra.GetProvisionableResources().OfType<AppConfigurationStore>().Single();
                store.SkuName = profile.AppConfigurationSku;
                store.DisableLocalAuth = true;
                if (profile.AppConfigurationPurgeProtection)
                {
                    store.EnablePurgeProtection = true;
                }
            });
        network.PrivateEndpoints.AddPrivateEndpoint(appConfiguration);
        if (profile.AppConfigurationPublicAccess)
        {
            appConfiguration.ConfigureInfrastructure(infra =>
                infra.GetProvisionableResources().OfType<AppConfigurationStore>().Single().PublicNetworkAccess = AppConfigurationPublicNetworkAccess.Enabled);
        }

        var keyVault = builder.AddAzureKeyVault("kv")
            .ConfigureInfrastructure(infra =>
            {
                var vault = infra.GetProvisionableResources().OfType<KeyVaultService>().Single();
                vault.Properties.EnableRbacAuthorization = true;
                vault.Properties.EnableSoftDelete = true;
                vault.Properties.NetworkRuleSet = new KeyVaultNetworkRuleSet
                {
                    DefaultAction = KeyVaultNetworkRuleAction.Deny,
                    Bypass = KeyVaultNetworkRuleBypassOption.None,
                };
                if (profile.KeyVaultPurgeProtection)
                {
                    vault.Properties.EnablePurgeProtection = true;
                }
            });
        network.PrivateEndpoints.AddPrivateEndpoint(keyVault);

        return new ConfigurationStores(appConfiguration, keyVault);
    }
}
