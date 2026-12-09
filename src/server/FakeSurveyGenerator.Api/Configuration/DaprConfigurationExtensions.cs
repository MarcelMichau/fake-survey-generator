using Dapr.Client;
using Dapr.Extensions.Configuration;

namespace FakeSurveyGenerator.Api.Configuration;

internal static class DaprConfigurationExtensions
{
    private const string DaprHttpPortEnvVar = "DAPR_HTTP_PORT";

    extension(IHostApplicationBuilder builder)
    {
        public IHostApplicationBuilder AddDaprConfiguration()
        {
            builder.Services.AddDaprClient();

            if (Environment.GetEnvironmentVariable(DaprHttpPortEnvVar) is not null)
                builder.Configuration.AddDaprSecretStore("secrets", new DaprClientBuilder().Build(), TimeSpan.FromSeconds(10));

            return builder;
        }
    }
}