using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace FakeSurveyGenerator.Modularity;

public sealed record ExternalHttpService(string Name, bool UseInApi = false, bool UseInWorker = false, bool RequiresSecrets = false);

public static class HttpClientExtensions
{
    public static IHttpClientBuilder ConfigureStandardBudget(this IHttpClientBuilder client, Action<HttpStandardResilienceOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return client.ConfigureStandardBudget((_, options) => configure(options));
    }

    public static IHttpClientBuilder ConfigureStandardBudget(this IHttpClientBuilder client,
        Action<IServiceProvider, HttpStandardResilienceOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(configure);
#pragma warning disable EXTEXP0001
        client.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
        client.AddStandardResilienceHandler().Configure((options, services) => configure(services, options));
        return client;
    }
}
