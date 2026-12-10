using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.Identity.Web;

namespace FakeSurveyGenerator.Modularity;

public sealed record RequiredPermissionMetadata(string Permission, string? UserRole = null)
{
    public string Scope => Permission;

    public string AppRole => Permissions.AppRoleFor(Permission);
}

public static class Permissions
{
    public static string AppRoleFor(string permission) => $"{permission}.All";

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission, string? userRole = null)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        var required = new RequiredPermissionMetadata(permission, userRole);
        builder
            .RequireAuthorization()
            .RequireScopeOrAppPermission([required.Scope], [required.AppRole])
            .WithMetadata(required);

        if (userRole is not null)
        {
            builder.RequireAuthorization(policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => TokenActor.IsDelegated(context.User)
                    ? HasScope(context.User, required.Scope) && HasRole(context.User, userRole)
                    : HasRole(context.User, required.AppRole)));
        }

        return builder;
    }

    private static bool HasScope(ClaimsPrincipal user, string scope) =>
        user.Claims.Where(claim => claim.Type is ClaimConstants.Scp or ClaimConstants.Scope)
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scope, StringComparer.Ordinal);

    public static bool HasRole(ClaimsPrincipal user, string role)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.HasClaim(claim => claim.Type is ClaimConstants.Roles or ClaimTypes.Role && claim.Value == role);
    }
}
