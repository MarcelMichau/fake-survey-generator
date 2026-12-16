# External HTTP services

The application has no public API dependencies by default. Give each provider a stable lowercase DNS label.
Put its HTTPS origin in the AppHost's `appsettings.json`. Keep the path, credentials and business settings out of the origin.

```json
{
  "ExternalServices": {
    "rates": { "Url": "https://rates.example.org" }
  }
}
```

## Declare the callers

Add the following members to a module. Set `UseInWorker: true` separately if a message consumer needs the service.
A job runs in its own process. Both the API and the job must register their client.

```csharp
public IReadOnlyList<ExternalHttpService> ExternalServices =>
    [new("rates", UseInApi: true)];

public IReadOnlyList<JobDescription> Jobs =>
    [JobDescription.For<RefreshRates>("refresh-rates", "0 4 * * *",
        JobAccess.None, AddRates, externalServices: ["rates"])];

private static void AddRates(IHostApplicationBuilder builder)
{
    builder.Services.AddHttpClient<IRates, Rates>("rates",
        http => http.BaseAddress = new Uri("https+http://rates"))
        .ConfigureStandardBudget(options =>
        {
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
            options.Retry.MaxRetryAttempts = 1;
            options.Retry.Delay = TimeSpan.FromMilliseconds(200);
        });
}
```

Call `AddRates(builder)` from `AddApi` too. Use relative request paths such as `today`. Aspire service discovery
selects the declared HTTPS endpoint or the system test's loopback HTTP stub. The AppHost validates HTTPS origins
and references each service only from its callers. Multiple modules may share a name if they agree on secret access.
Each job must name a service declared by its own module. References configure discovery, not outbound network policy.

## Timeouts and failures

The example is for a GET. The [standard handler](https://learn.microsoft.com/dotnet/core/resilience/http-resilience)
retries unsafe methods too. For provider writes use an upstream idempotency key or explicitly disable retries
for those methods. Keep the whole operation, including reading response bodies and saving, inside the request
deadline and `IdempotencyEndpoints.Lease`. Propagate caller cancellation. The default handler shares a pipeline
across clients. `ConfigureStandardBudget` replaces it for one named client and confines the library's experimental
removal API to one call. Configuring a guessed `client-standard` option name has no effect on the shared handler.

For a configurable budget, register the module settings in each calling host, including jobs. Resolve
`IOptions<T>.Value` inside the callback so the module validator runs before the pipeline uses those settings.
The service provider is the root provider. Use startup settings here and avoid scoped services.

```csharp
builder.Services.AddOptions<RateBudget>().BindConfiguration("Rates")
    .Validate(settings => settings.Retries is 1 or 2, "Rates:Retries must be 1 or 2.");
builder.Services.AddHttpClient<IRates, Rates>("rates",
    http => http.BaseAddress = new Uri("https+http://rates"))
    .ConfigureStandardBudget((services, options) =>
    {
        var settings = services.GetRequiredService<IOptions<RateBudget>>().Value;
        options.Retry.MaxRetryAttempts = settings.Retries;
    });
```

Use this registration in place of the fixed budget above. Give `RateBudget` a public `int Retries`
property with a valid default, or provide the setting in every environment. The standard handler
validates its pipeline at startup and always reads `RateBudget` in this callback. Adding
`ValidateOnStart()` to the same budget would report an invalid value twice. Keep credentials and
other independently used settings in separate options with their own `ValidateOnStart()`.

Use `HybridCache.GetOrCreateAsync` for successful lookups. Include all inputs that change the answer in the key.
Translate transient failures **outside** the cache factory to avoid caching an outage. A new job has a cold cache.
Choose the outage policy in the handler. For optional data store an explicit unchecked outcome. When the operation
must stop, return an `UnavailableError` in the handler's union, map it with `error.ToProblem(http.Response)` and
declare `.ProducesProblem(503)`. Pass a positive optional delay for `Retry-After`. The idempotency filter releases
the claim on 5xx. Use safe details and keep tokens, raw queries and personal data out of telemetry.

## First paid provider

Keep provider keys outside `Runtime:`. In Azure, App Configuration loads after Key Vault and wins
collisions under `Runtime:*`. Use a dedicated key such as `Rates:ApiKey`.

When `ExternalSecrets:Enabled` is true, the API, Worker and jobs load the dedicated provider store
after environment variables and command-line arguments. ServiceDefaults user secrets in Development
and Key Vault in Azure override those sources. Reserve the store for provider keys only.
Remove duplicate entries and rotate the value in that store. Never pass credentials on the command line
or through environment variables.

1. Set `RequiresSecrets: true` in the service declaration. Bind `Rates:ApiKey` to a module option with a required
   validator and `ValidateOnStart` only where the client is registered. Supply the key via the provider's
   authentication header. Do not log it or place it in the resource URL, AppHost settings, CI or deploy state.
2. In Development prefer the stub. For a real development key, use `dotnet user-secrets set` targeting
   `src/Hosts/FakeSurveyGenerator.ServiceDefaults` with the key `Rates:ApiKey`. Use the command's JSON stdin support to keep
   values out of shell history. This project has its own generated ID shared by the consuming hosts, separate
   from the API signing key. Store only provider keys there. [User secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets)
   are unencrypted local files, for development only. A job uses the same source. Restart after changing a key.
3. In Azure provision the private vault first, before deploying a revision that requires a key. Have an authorized
   operator on the private network populate `Rates--ApiKey` out of band. [Aspire's provider](https://aspire.dev/integrations/cloud/azure/azure-key-vault/azure-key-vault-client/)
   loads it as `Rates:ApiKey` via managed identity. Deploy a new revision after rotation and verify before retiring the
   previous key. Review the published role assignments and rerun bootstrap if the deployment role list changes.
   Secrets User can read **all** secrets in that vault. Use separate vaults if providers need isolated access.
   When removing a grant, verify the existing assignment was removed in Azure.
4. Provide synthetic settings in test factories and architecture `TestHosts`. Keep tests offline. Never load a real
   vault in tests. The system fixture strips the development user-secrets opt-in for provider keys.

## Test at each boundary

For a module integration assembly, pass a factory when starting the existing fixture. Preserve the base settings and
replace the interface before migrations and validation. Keep fakes stateless or isolate per-test state.

```csharp
await fixture.StartAsync<TestAppHost.TestAppHost, BillingDbContext>(ct, settings => new BillingFactory(settings));

internal sealed class BillingFactory(IReadOnlyDictionary<string, string?> settings) : ApiFactory(settings)
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRates>();
            services.AddSingleton<IRates, FakeRates>();
        });
    }
}
```

Use `Microsoft.AspNetCore.TestHost` and `Microsoft.Extensions.DependencyInjection.Extensions` for the test extensions.
For system tests implement the partial method in a new file in the system test project. Register every declared
service. The fixture starts a loopback server per provider on a dynamic port and disposes it on retry and cleanup.

```csharp
using Microsoft.AspNetCore.Http;

namespace FakeSurveyGenerator.SystemTests;

public static partial class AppFixture
{
    static partial void ConfigureStubs(IDictionary<string, RequestDelegate> stubs)
    {
        stubs["rates"] = async http =>
        {
            if (http.Request.Method == "GET" && http.Request.Path == "/today")
                await http.Response.WriteAsync("1.25", http.RequestAborted);
            else
                http.Response.StatusCode = 404;
        };
    }
}
```

Assert the number of calls, the saved downstream result and the job exit code. Include an outage followed by a
successful retry with the same key. Assert that retries do not duplicate business effects.
