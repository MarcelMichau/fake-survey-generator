using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Modularity;

namespace FakeSurveyGenerator.Testing;

public static class AuthorizationMatrix
{
    public static Task<IReadOnlyList<string>> RunAsync(ApiFactory api, string routePrefix, CancellationToken cancellationToken) =>
        RunAsync(api, routePrefix, arrangeAuthorizedCaller: null, cancellationToken);

    public static async Task<IReadOnlyList<string>> RunAsync(
        ApiFactory api, string routePrefix, Func<TestCaller, CancellationToken, Task<TestCaller>>? arrangeAuthorizedCaller, CancellationToken cancellationToken,
        Func<RouteEndpoint, IReadOnlyDictionary<string, string>?>? routeValues = null)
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
            var path = PathFor(endpoint, api.Services, routeValues?.Invoke(endpoint));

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

            await ExpectCaller(TestCaller.Service(permission.AppRole), allowed: !permission.DelegatedOnly);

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

    public static string PathFor(RouteEndpoint endpoint, IServiceProvider services,
        IReadOnlyDictionary<string, string>? samples = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(services);
        var constraints = services.GetRequiredService<IInlineConstraintResolver>();
        var values = new RouteValueDictionary();
        if (AuthorizationRouteSamples.For(endpoint) is { } shared)
        {
            foreach (var (name, value) in shared)
            {
                values.Add(name, value);
            }
        }

        if (samples is not null)
        {
            foreach (var (name, value) in samples)
            {
                values[name] = value;
            }
        }

        return "/" + string.Join("/", endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
        {
            RoutePatternLiteralPart literal => literal.Content,
            RoutePatternParameterPart { Name: "version" } => "1",
            RoutePatternParameterPart parameter => Uri.EscapeDataString(ValueFor(parameter, constraints, values, endpoint.RoutePattern.RawText)),
            _ => "",
        }))));
    }

    private static string ValueFor(RoutePatternParameterPart parameter, IInlineConstraintResolver resolver, RouteValueDictionary values, string? route)
    {
        var constraints = parameter.ParameterPolicies
            .Select(policy => policy.ParameterPolicy as IRouteConstraint ?? (policy.Content is { } content ? resolver.ResolveConstraint(content) : null))
            .OfType<IRouteConstraint>()
            .ToList();
        string[] candidates = values[parameter.Name] is string sample
            ? [sample]
            : [Guid.NewGuid().ToString(), "1", "7", "1000000", "true", "2026-01-01", "a"];
        foreach (var candidate in candidates)
        {
            values[parameter.Name] = candidate;
            if (candidate.Length > 0 && constraints.All(constraint =>
                constraint.Match(null, null, parameter.Name, values, RouteDirection.IncomingRequest)))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException(
            $"No sample value satisfies '{parameter.Name}' in '{route}'. Check the endpoint's .WithName(...) and its entry in AuthorizationRouteSamples.cs, or an explicit routeValues override.");
    }
}
