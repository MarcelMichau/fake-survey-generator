using Microsoft.AspNetCore.Builder;
using Microsoft.Identity.Web;

namespace FakeSurveyGenerator.Modularity;

public sealed record RequiredPermissionMetadata(string Permission)
{
    public string Scope => Permission;

    public string AppRole => Permissions.AppRoleFor(Permission);
}

public static class Permissions
{
    public static string AppRoleFor(string permission) => $"{permission}.All";

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        var required = new RequiredPermissionMetadata(permission);
        return builder
            .RequireAuthorization()
            .RequireScopeOrAppPermission([required.Scope], [required.AppRole])
            .WithMetadata(required);
    }
}
