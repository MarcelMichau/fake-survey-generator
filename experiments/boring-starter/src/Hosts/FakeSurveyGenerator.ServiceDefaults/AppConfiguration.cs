using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.Hosting;

public static class AppConfiguration
{
    public const string ConnectionName = "config";

    public const string RuntimeKeyFilter = "Runtime:*";

    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    public static TBuilder AddAppConfiguration<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(ConnectionName)))
        {
            return builder;
        }

        builder.AddAzureAppConfiguration(ConnectionName, configureOptions: options =>
            options.Select(RuntimeKeyFilter)
                .ConfigureRefresh(refresh => refresh.RegisterAll().SetRefreshInterval(RefreshInterval))
                .UseFeatureFlags(flags => flags.SetRefreshInterval(RefreshInterval)));
        builder.Services.AddAzureAppConfiguration();
        return builder;
    }
}
