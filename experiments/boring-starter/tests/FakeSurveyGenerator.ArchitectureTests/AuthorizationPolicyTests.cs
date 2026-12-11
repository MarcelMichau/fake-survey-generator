using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class AuthorizationPolicyTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Endpoints_DefaultPolicyAllowsEveryone_StillDenyCallersWithoutThePermission()
    {
        await using var api = new PermissiveDefaultPolicyApi();
        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Endpoint: endpoint, Permission: endpoint.Metadata.GetMetadata<RequiredPermissionMetadata>()))
            .Where(pair => pair.Permission is not null)
            .ToList();
        var failures = new List<string>();

        foreach (var (endpoint, permission) in endpoints)
        {
            var path = AuthorizationMatrix.PathFor(endpoint, api.Services);
            using (var anonymous = api.CreateClient())
            {
                await ExpectAsync(anonymous, endpoint, path, "no token", HttpStatusCode.Unauthorized, failures);
            }

            List<TestCaller> denied = [TestCaller.User("Unrelated.Permission"), TestCaller.Service(permission!.Scope)];
            if (permission.UserRole is not null)
            {
                denied.Add(TestCaller.User(permission.Scope));
            }

            if (permission.DelegatedOnly)
            {
                denied.Add(TestCaller.Service(permission.AppRole));
            }

            foreach (var caller in denied)
            {
                using var client = api.CreateClient(caller);
                await ExpectAsync(client, endpoint, path, caller.ToString(), HttpStatusCode.Forbidden, failures);
            }
        }

        DependencyRuleTests.AssertNoViolations(failures, "RequirePermission enforces its policy without relying on the default policy.");
    }

    private async Task ExpectAsync(HttpClient client, RouteEndpoint endpoint, string path, string caller, HttpStatusCode expected, List<string> failures)
    {
        var method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PUT" or "PATCH")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, TestContext.CancellationToken);
        if (response.StatusCode != expected)
        {
            failures.Add($"{method} {path} as {caller}: {(int)response.StatusCode}, expected {(int)expected}");
        }
    }

    private sealed class PermissiveDefaultPolicyApi : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services => services.PostConfigure<AuthorizationOptions>(options =>
                options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAssertion(_ => true).Build()));
        }
    }
}
