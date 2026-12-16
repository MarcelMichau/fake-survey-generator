using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace FakeSurveyGenerator.SystemTests;

public static partial class AppFixture
{
    private static readonly List<WebApplication> s_stubs = [];

    static partial void ConfigureStubs(IDictionary<string, RequestDelegate> stubs);

    private static async Task ReplaceExternalServicesAsync(IDistributedApplicationTestingBuilder builder, CancellationToken ct)
    {
        var handlers = new Dictionary<string, RequestDelegate>(StringComparer.Ordinal);
        ConfigureStubs(handlers);
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var service in builder.Resources.OfType<ExternalServiceResource>())
        {
            if (!handlers.TryGetValue(service.Name, out var handler))
            {
                throw new InvalidOperationException($"Register a loopback stub for '{service.Name}' in AppFixture.ConfigureStubs.");
            }

            var web = WebApplication.CreateSlimBuilder();
            web.WebHost.UseUrls("http://127.0.0.1:0");
            var stub = web.Build();
            s_stubs.Add(stub);
            stub.Run(handler);
            await stub.StartAsync(ct);
            overrides.Add(service.Name, stub.Urls.Single());
        }

        foreach (var resource in builder.Resources.OfType<IResourceWithEnvironment>())
        {
            builder.CreateResourceBuilder(resource).WithEnvironment(context =>
            {
                var variables = context.EnvironmentVariables;
                variables.Remove("ExternalSecrets__Enabled");
                foreach (var (name, address) in overrides)
                {
                    var prefix = $"services__{name}__";
                    var keys = variables.Keys.Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
                    var alias = name.Replace('-', '_').ToUpperInvariant();
                    if (keys.Length == 0 && !variables.ContainsKey(alias))
                    {
                        continue;
                    }

                    foreach (var key in keys)
                    {
                        variables.Remove(key);
                    }

                    variables[$"{prefix}http__0"] = address;
                    variables[alias] = address;
                }
            });
        }
    }

    private static async Task StopStubsAsync()
    {
        foreach (var stub in s_stubs)
        {
            await stub.DisposeAsync();
        }

        s_stubs.Clear();
    }
}
