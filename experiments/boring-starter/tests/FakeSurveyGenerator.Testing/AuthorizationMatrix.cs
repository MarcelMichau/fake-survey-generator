using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Modularity;

namespace FakeSurveyGenerator.Testing;

public static class AuthorizationMatrix
{
    public static Task<IReadOnlyList<string>> RunAsync(ApiFactory api, string routePrefix, CancellationToken cancellationToken) =>
        RunAsync(api, routePrefix, arrangeAuthorizedCaller: null, cancellationToken);

    public static async Task<IReadOnlyList<string>> RunAsync(
        ApiFactory api, string routePrefix, Func<TestCaller, CancellationToken, Task<TestCaller>>? arrangeAuthorizedCaller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(api);

        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Endpoint: endpoint, Permission: endpoint.Metadata.GetMetadata<RequiredPermissionMetadata>()))
            .Where(pair => pair.Permission is not null && pair.Endpoint.RoutePattern.RawText!.Contains(routePrefix, StringComparison.Ordinal))
            .ToList();

        var failures = new List<string>();
        if (endpoints.Count == 0)
        {
            failures.Add($"No endpoints with a permission under '{routePrefix}'.");
            return failures;
        }

        foreach (var (endpoint, permission) in endpoints)
        {
            var method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single();
            var path = PathFor(endpoint);

            using (var anonymous = api.CreateClient())
            {
                await Expect(anonymous, "no token", allowed: false, HttpStatusCode.Unauthorized);
            }

            await ExpectCaller(TestCaller.User("Unrelated.Permission"), allowed: false);
            await ExpectCaller(TestCaller.Service(permission!.Scope), allowed: false);
            if (permission.UserRole is { } userRole)
            {
                await ExpectCaller(TestCaller.User(permission.Scope), allowed: false);
                await ExpectCaller(TestCaller.User("Unrelated.Permission") with { UserRoles = [userRole] }, allowed: false);
                await ExpectCaller(TestCaller.User(permission.Scope) with { UserRoles = [userRole] }, allowed: true);
            }
            else
            {
                await ExpectCaller(TestCaller.User(permission.Scope), allowed: true);
            }

            await ExpectCaller(TestCaller.Service(permission.AppRole), allowed: true);

            async Task ExpectCaller(TestCaller caller, bool allowed)
            {
                if (allowed && arrangeAuthorizedCaller is not null)
                {
                    caller = await arrangeAuthorizedCaller(caller, cancellationToken);
                }

                using var client = api.CreateClient(caller);
                await Expect(client, caller.ToString(), allowed, HttpStatusCode.Forbidden);
            }

            async Task Expect(HttpClient client, string caller, bool allowed, HttpStatusCode denial)
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                if (method is "POST" or "PUT" or "PATCH")
                {
                    request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                }

                using var response = await client.SendAsync(request, cancellationToken);
                var ok = allowed
                    ? response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    : response.StatusCode == denial;
                if (!ok)
                {
                    failures.Add($"{method} {path} as {caller}: {(int)response.StatusCode}, expected {(allowed ? "not 401 or 403" : ((int)denial).ToString(CultureInfo.InvariantCulture))}");
                }
            }
        }

        return failures;
    }

    public static string PathFor(RouteEndpoint endpoint) =>
        "/" + string.Join("/", endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
        {
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart literal => literal.Content,
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "version" } => "1",
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart parameter => SampleValue(parameter),
            _ => "",
        }))));

    private static string SampleValue(Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart parameter)
    {
        var constraints = parameter.ParameterPolicies.Select(policy => policy.Content?.Split('(')[0]).ToList();
        if (constraints.Any(constraint => constraint is "int" or "long" or "min" or "max" or "range"))
        {
            return "1";
        }

        return constraints.Contains("bool") ? "true" : Guid.NewGuid().ToString();
    }
}
