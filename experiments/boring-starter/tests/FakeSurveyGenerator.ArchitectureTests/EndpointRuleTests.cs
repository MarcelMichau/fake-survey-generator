using System.Net;
using System.Reflection;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class EndpointRuleTests
{
    private static ApiFactory s_api = null!;

    [ClassInitialize]
    public static void Start(TestContext context) => s_api = new ApiFactory();

    [ClassCleanup]
    public static void Stop() => s_api.Dispose();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task HealthLive_AnonymousCaller_ReturnsHealthy()
    {
        using var client = s_api.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("Healthy", await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task HealthReady_AnonymousCaller_IsNotChallenged()
    {
        // No database here, so readiness may be Unhealthy (503); what matters is that probes need no token.
        using var client = s_api.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.CancellationToken);

        Assert.IsTrue(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable, $"Got {(int)response.StatusCode}");
    }

    [TestMethod]
    public void HealthEndpoints_Metadata_AllowAnonymous()
    {
        var health = Endpoints().Where(IsHealth).ToList();

        Assert.HasCount(2, health);
        foreach (var endpoint in health)
        {
            Assert.IsNotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>(), $"{endpoint.DisplayName} must allow anonymous callers (probes).");
        }
    }

    [TestMethod]
    public void Endpoints_ExceptHealth_DeclareAPermission()
    {
        var violations = ApiEndpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<RequiredPermissionMetadata>() is null
                               || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => $"{endpoint.DisplayName} declares no permission: add .RequirePermission(<Module>Permissions.<Name>)")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Every endpoint except health declares a permission (rule 8).");
    }

    [TestMethod]
    public void CreateEndpoints_RequireIdempotencyKey()
    {
        var violations = ApiEndpoints()
            .Where(endpoint => Methods(endpoint).Contains("POST") && !HasIdParameter(endpoint))
            .Where(endpoint => endpoint.Metadata.GetMetadata<RequiresIdempotencyKey>() is null)
            .Select(endpoint => $"{endpoint.DisplayName} creates a resource without .RequireIdempotencyKey()")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Every create-style POST requires an Idempotency-Key (rule 9).");
    }

    [TestMethod]
    public void StateChangesToExistingResources_RequireIfMatch()
    {
        var violations = ApiEndpoints()
            .Where(endpoint => !Methods(endpoint).Contains("GET") && HasIdParameter(endpoint))
            .Where(endpoint => endpoint.Metadata.GetMetadata<RequiresIfMatch>() is null)
            .Select(endpoint => $"{endpoint.DisplayName} changes an existing resource without .RequireIfMatch()")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Every state change to an existing resource requires If-Match (rule 10).");
    }

    [TestMethod]
    public void Endpoints_ExceptHealth_AreVersioned()
    {
        var violations = ApiEndpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<ApiVersionMetadata>() is null
                               || !endpoint.RoutePattern.RawText!.StartsWith("/v{version:apiVersion}/", StringComparison.Ordinal))
            .Select(endpoint => $"{endpoint.DisplayName} is not in the versioned group: map it from api.Map<Module>()")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Every endpoint belongs to the versioned group (rule 11).");
    }

    [TestMethod]
    public void Modules_ExposeAnAuditEndpointWithAnAuditPermission()
    {
        var violations = new List<string>();
        foreach (var module in SolutionAssemblies.InLayer(Layer.Module))
        {
            var audit = ApiEndpoints().Where(endpoint => DeclaringAssembly(endpoint) == module
                                                         && Methods(endpoint).Contains("GET")
                                                         && endpoint.RoutePattern.RawText!.EndsWith("/audit", StringComparison.Ordinal));
            if (audit.All(endpoint => endpoint.Metadata.GetMetadata<RequiredPermissionMetadata>()?.Permission.EndsWith(".Audit.Read", StringComparison.Ordinal) != true))
            {
                violations.Add($"{SolutionAssemblies.NameOf(module)} has no GET .../audit endpoint requiring a <Module>.Audit.Read permission.");
            }
        }

        DependencyRuleTests.AssertNoViolations(violations, "Every module exposes an audit read endpoint protected by an audit permission (rule 12).");
    }

    private static List<RouteEndpoint> Endpoints() =>
        [.. s_api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    private static IEnumerable<RouteEndpoint> ApiEndpoints() =>
        Endpoints().Where(endpoint => !IsHealth(endpoint)
                                      && !endpoint.RoutePattern.RawText!.StartsWith("/openapi", StringComparison.Ordinal)
                                      && !endpoint.RoutePattern.RawText.StartsWith("/scalar", StringComparison.Ordinal));

    private static bool IsHealth(RouteEndpoint endpoint) => endpoint.RoutePattern.RawText!.StartsWith("/health", StringComparison.Ordinal);

    private static IReadOnlyList<string> Methods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];

    private static bool HasIdParameter(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.Parameters.Any(parameter => parameter.Name.Equals("id", StringComparison.OrdinalIgnoreCase)
                                                          || parameter.Name.EndsWith("Id", StringComparison.Ordinal));

    private static Assembly? DeclaringAssembly(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<MethodInfo>()?.DeclaringType?.Assembly;
}
