using Asp.Versioning.ApiExplorer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Modularity;

namespace FakeSurveyGenerator.Platform;

internal sealed class ApiVersionDocumentNames(IApiVersionDescriptionProvider versions) : IAdditionalOpenApiDocumentNameResolver
{
    public IEnumerable<string> ResolveDocumentNames() => versions.ApiVersionDescriptions.Select(version => version.GroupName);
}

internal sealed record EntraDocsSignIn(Uri AuthorizationUrl, Uri TokenUrl, string ClientId, string ScopePrefix)
{
    public string ScopeFor(string scope) => $"{ScopePrefix.TrimEnd('/')}/{scope}";

    public static EntraDocsSignIn? From(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var oauth = services.GetRequiredService<IOptions<ApiOptions>>().Value.Docs.OAuth;
        var tenant = configuration["AzureAd:TenantId"];
        if (string.IsNullOrWhiteSpace(oauth.ClientId) || string.IsNullOrWhiteSpace(oauth.ScopePrefix)
            || (oauth.Authority is null && string.IsNullOrWhiteSpace(tenant)))
        {
            return null;
        }

        var issuer = oauth.Authority?.AbsoluteUri ?? $"{(configuration["AzureAd:Instance"] ?? "https://login.microsoftonline.com/").TrimEnd('/')}/{tenant}";
        var authority = $"{issuer.TrimEnd('/')}/oauth2/v2.0";
        return new EntraDocsSignIn(new Uri($"{authority}/authorize"), new Uri($"{authority}/token"), oauth.ClientId, oauth.ScopePrefix);
    }
}

internal static class ApiDocTransformers
{
    public const string OAuthScheme = "Entra";

    public const string BearerScheme = "Bearer";

    private static void AppendNote(OpenApiOperation operation, string note) =>
        operation.Description = string.IsNullOrEmpty(operation.Description) ? note : $"{operation.Description}\n\n{note}";

    public static void Configure(OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, context, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();

            if (EntraDocsSignIn.From(context.ApplicationServices) is { } signIn)
            {
                var scopes = context.DescriptionGroups
                    .SelectMany(group => group.Items)
                    .SelectMany(item => item.ActionDescriptor.EndpointMetadata.OfType<RequiredPermissionMetadata>())
                    .Select(permission => permission.Scope)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToDictionary(signIn.ScopeFor, scope => $"{scope} (users; services use the {Permissions.AppRoleFor(scope)} app role)");
                document.Components.SecuritySchemes[OAuthScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.OAuth2,
                    Description = "Sign in with Entra ID (authorization code + PKCE).",
                    Flows = new OpenApiOAuthFlows
                    {
                        AuthorizationCode = new OpenApiOAuthFlow { AuthorizationUrl = signIn.AuthorizationUrl, TokenUrl = signIn.TokenUrl, Scopes = scopes },
                    },
                };
            }
            else
            {
                document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Entra ID access token (dotnet user-jwts locally). Users need the scope, services the app role (<permission>.All).",
                };
            }

            return Task.CompletedTask;
        });

        options.AddOperationTransformer((operation, context, _) =>
        {
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;

            if (metadata.OfType<RequiredPermissionMetadata>().LastOrDefault() is { } permission)
            {
                if (permission.UserRole is { } userRole)
                {
                    AppendNote(operation, $"Delegated callers also need the {userRole} role.");
                }

                if (permission.DelegatedOnly)
                {
                    AppendNote(operation, $"Users only: services can't call it, even with the {permission.AppRole} app role.");
                }

                var signIn = EntraDocsSignIn.From(context.ApplicationServices);
                operation.Security ??= [];
                operation.Security.Add(signIn is null
                    ? new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = permission.DelegatedOnly ? [permission.Scope] : [permission.Scope, permission.AppRole] }
                    : new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(OAuthScheme, context.Document)] = [signIn.ScopeFor(permission.Scope)] });
            }

            if (metadata.OfType<RequiresIdempotencyKey>().Any())
            {
                AddHeader(operation, IdempotencyEndpoints.HeaderName, "Client-generated unique key (e.g. a UUID). A retry with the same key and body replays the first response.");
            }

            if (metadata.OfType<RequiresIfMatch>().Any())
            {
                AddHeader(operation, IfMatch.HeaderName, "The ETag from the last read of this resource.");
            }

            return Task.CompletedTask;
        });
    }

    private static void AddHeader(OpenApiOperation operation, string name, string description)
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = name,
            In = ParameterLocation.Header,
            Required = true,
            Description = description,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        });
    }
}
