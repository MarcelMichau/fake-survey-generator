using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.Hosting;

public static class ExternalSecrets
{
    public static void AddExternalSecrets(this IHostApplicationBuilder builder, bool development)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!builder.Configuration.GetValue<bool>("ExternalSecrets:Enabled"))
        {
            return;
        }

        if (development)
        {
            builder.Configuration.AddUserSecrets<ProviderSecrets>(optional: true);
            return;
        }

        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("kv")))
        {
            throw new InvalidOperationException("The external service requires a Key Vault reference named 'kv'.");
        }

        builder.Configuration.AddAzureKeyVaultSecrets("kv");
    }

    private sealed class ProviderSecrets;
}
