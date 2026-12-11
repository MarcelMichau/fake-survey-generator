using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed partial class EndpointRuleTests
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
    public void Modules_ExposeAnAuditEndpointWithAnAuditPermissionAndUserRole()
    {
        var violations = new List<string>();
        foreach (var module in SolutionAssemblies.InLayer(Layer.Module))
        {
            var audit = ApiEndpoints().Where(endpoint => DeclaringAssembly(endpoint) == module
                                                         && Methods(endpoint).Contains("GET")
                                                         && endpoint.RoutePattern.RawText!.EndsWith("/audit", StringComparison.Ordinal))
                .Select(endpoint => endpoint.Metadata.GetMetadata<RequiredPermissionMetadata>())
                .ToList();
            if (audit.All(permission => permission?.Permission.EndsWith(".Audit.Read", StringComparison.Ordinal) != true))
            {
                violations.Add($"{SolutionAssemblies.NameOf(module)} has no GET .../audit endpoint requiring a <Module>.Audit.Read permission.");
            }
            else if (audit.Any(permission => permission?.Permission.EndsWith(".Audit.Read", StringComparison.Ordinal) == true && permission.UserRole is null))
            {
                violations.Add($"{SolutionAssemblies.NameOf(module)}'s audit endpoint requires no user role: add .RequirePermission(<Module>Permissions.AuditRead, <Module>Roles.Auditor).");
            }
        }

        DependencyRuleTests.AssertNoViolations(violations, "Every module exposes an audit read endpoint protected by an audit permission and a user role (rule 12).");
    }

    [TestMethod]
    public void UserRoles_RequiredByEndpoints_AreDeclaredByTheirModule()
    {
        var violations = ApiEndpoints()
            .Select(endpoint => (Endpoint: endpoint, Permission: endpoint.Metadata.GetMetadata<RequiredPermissionMetadata>()))
            .Where(pair => pair.Permission?.UserRole is not null)
            .Where(pair => ModuleCatalog.All.SingleOrDefault(module => module.GetType().Assembly == DeclaringAssembly(pair.Endpoint)) is not { } module
                           || !module.UserRoles.Contains(pair.Permission!.UserRole!, StringComparer.Ordinal))
            .Select(pair => $"{pair.Endpoint.DisplayName} requires user role '{pair.Permission!.UserRole}', which its module doesn't list in IModule.UserRoles")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Every user role an endpoint requires is declared by its module (rule 12a).");
    }

    [TestMethod]
    public void UserRoles_Declared_AreNamedAfterTheModuleAndDifferFromEveryPermission()
    {
        var permissionValues = ModuleCatalog.Permissions.SelectMany(permission => new[] { permission, Permissions.AppRoleFor(permission) })
            .ToHashSet(StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (var module in ModuleCatalog.All)
        {
            var prefixes = module.Permissions.Select(permission => permission.Split('.')[0] + ".").Distinct(StringComparer.Ordinal).ToList();
            foreach (var role in module.UserRoles)
            {
                if (!PermissionFormat().IsMatch(role) || !prefixes.Any(prefix => role.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    violations.Add($"{module.Name}: user role '{role}' isn't named <Module>.<Name> after the module's permissions ({string.Join(", ", prefixes)}).");
                }

                if (permissionValues.Contains(role) || role.EndsWith(".All", StringComparison.Ordinal))
                {
                    violations.Add($"{module.Name}: user role '{role}' has the same value as a scope or app role; Entra rejects duplicate values.");
                }
            }
        }

        DependencyRuleTests.AssertNoViolations(violations, "Every user role is named <Module>.<Name> and differs from every scope and app role (rule 12a).");
    }

    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+$")]
    private static partial Regex PermissionFormat();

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
