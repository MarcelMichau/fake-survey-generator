using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Identity.Web;

namespace FakeSurveyGenerator.Modularity;

public sealed record RequiredPermissionMetadata(string Permission, string? UserRole = null, bool DelegatedOnly = false)
{
    public string Scope => Permission;

    public string AppRole => Permissions.AppRoleFor(Permission);
}

public static class Permissions
{
    public static string AppRoleFor(string permission) => $"{permission}.All";

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission, string? userRole = null, bool delegatedOnly = false)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        if (userRole is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userRole);
        }

        var required = new RequiredPermissionMetadata(permission, userRole, delegatedOnly);
        return builder
            .RequireAuthorization(PolicyFor(required))
            .WithMetadata(required);
    }

    public static AuthorizationPolicy PolicyFor(RequiredPermissionMetadata required)
    {
        ArgumentNullException.ThrowIfNull(required);

        var policy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new ScopeOrAppPermissionAuthorizationRequirement([required.Scope], required.DelegatedOnly ? [] : [required.AppRole]));

        if (required.UserRole is { } userRole)
        {
            policy.AddRequirements(new UserRoleRequirement(userRole));
        }

        return policy.Build();
    }
}

public sealed class UserRoleRequirement(string userRole) : AuthorizationHandler<UserRoleRequirement>, IAuthorizationRequirement
{
    public string UserRole { get; } = userRole;

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, UserRoleRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requirement);

        if (!TokenActor.IsDelegated(context.User) || HasRole(context.User, requirement.UserRole))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }

    private static bool HasRole(ClaimsPrincipal user, string role) =>
        user.HasClaim(claim => claim.Type is ClaimConstants.Roles or ClaimConstants.Role or ClaimTypes.Role && claim.Value == role);

    public override string ToString() => $"Delegated callers need the {UserRole} role.";
}
