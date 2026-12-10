using System.Net;
using System.Text;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Modularity;

namespace FakeSurveyGenerator.Testing;

public static class AuthorizationMatrix
{
    public static async Task<IReadOnlyList<string>> RunAsync(ApiFactory api, string routePrefix, CancellationToken cancellationToken)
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
            var path = Path(endpoint);

            using var anonymous = api.CreateClient();
            using var unauthorized = api.CreateUserClient("Unrelated.Permission");
            using var user = permission!.UserRole is { } role
                ? api.CreateUserClientWithRoles(ApiFactory.NewObjectId(), [role], permission.Scope)
                : api.CreateUserClient(permission.Scope);
            using var userWithoutRole = api.CreateUserClient(permission.Scope);
            using var service = api.CreateServiceClient(permission.AppRole);
            using var userWithRole = api.CreateServiceClient(permission.Scope);

            await Expect(anonymous, "no token", status => status == HttpStatusCode.Unauthorized);
            await Expect(unauthorized, "token without the permission", status => status == HttpStatusCode.Forbidden);
            await Expect(userWithRole, "app role equal to the scope name", status => status == HttpStatusCode.Forbidden);
            if (permission.UserRole is not null)
            {
                await Expect(userWithoutRole, $"user with scope {permission.Scope} but not role {permission.UserRole}", status => status == HttpStatusCode.Forbidden);
            }

            await Expect(user, $"user with scope {permission.Scope}{(permission.UserRole is null ? "" : $" and role {permission.UserRole}")}", status => status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden));
            await Expect(service, $"service with app role {permission.AppRole}", status => status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden));

            async Task Expect(HttpClient client, string caller, Func<HttpStatusCode, bool> ok)
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                if (method is "POST" or "PUT" or "PATCH")
                {
                    request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                }

                using var response = await client.SendAsync(request, cancellationToken);
                if (!ok(response.StatusCode))
                {
                    failures.Add($"{method} {path} as {caller}: {(int)response.StatusCode}");
                }
            }
        }

        return failures;
    }

    private static string Path(RouteEndpoint endpoint) =>
        "/" + string.Join("/", endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
        {
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart literal => literal.Content,
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "version" } => "1",
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart => Guid.NewGuid().ToString(),
            _ => "",
        }))));
}
