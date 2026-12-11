using FakeSurveyGenerator.Modularity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;

namespace FakeSurveyGenerator.Api;

internal static class CustomerIdentity
{
    public const string Scheme = "ExternalId";

    private const string IssuerRouter = "Token";

    public static Action<AuthenticationBuilder>? SplitByIssuer(IConfiguration configuration)
    {
        var customerIssuer = configuration[$"Authentication:Schemes:{Scheme}:ValidIssuer"];
        if (string.IsNullOrWhiteSpace(customerIssuer))
        {
            return null;
        }

        return authentication =>
        {
            authentication
                .AddPolicyScheme(IssuerRouter, null, options => options.ForwardDefaultSelector = http =>
                    string.Equals(IssuerOf(http.Request), customerIssuer, StringComparison.Ordinal) ? Scheme : JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(Scheme);
            authentication.Services.Configure<AuthenticationOptions>(options => options.DefaultScheme = IssuerRouter);
            authentication.Services.PostConfigure<JwtBearerOptions>(Scheme, options =>
                RequireTokenKind(options, delegated: true, "Customer identity tokens must be delegated user tokens."));
            authentication.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                RequireTokenKind(options, delegated: false, "Workforce tokens are accepted only for services."));
        };
    }

    private static void RequireTokenKind(JwtBearerOptions options, bool delegated, string failure)
    {
        options.Events ??= new JwtBearerEvents();
        var validated = options.Events.OnTokenValidated;
        options.Events.OnTokenValidated = async context =>
        {
            await validated(context);
            if (context.Result is null && context.Principal is { } principal && TokenActor.IsDelegated(principal) != delegated)
            {
                context.Fail(failure);
            }
        };
    }

    private static string? IssuerOf(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = header[prefix.Length..].Trim();
        var handler = new JsonWebTokenHandler();
        return handler.CanReadToken(token) ? handler.ReadJsonWebToken(token).Issuer : null;
    }
}
