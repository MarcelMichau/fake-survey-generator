using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class AuthenticationHookTests
{
    private const string Permission = "Probe.Read";
    private const string CustomerScheme = "customers";
    private const string CustomerIssuer = "https://customers.example.test/";
    private const string CustomerAudience = "customer-api";
    private const string IssuerRouter = "by-issuer";

    private static readonly SymmetricSecurityKey s_customerKey = new(RandomNumberGenerator.GetBytes(32));

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("customer issuer, with the scope", true, Permission, HttpStatusCode.OK)]
    [DataRow("customer issuer, another scope", true, "Unrelated.Permission", HttpStatusCode.Forbidden)]
    [DataRow("default issuer, with the scope", false, Permission, HttpStatusCode.OK)]
    [DataRow("default issuer, another scope", false, "Unrelated.Permission", HttpStatusCode.Forbidden)]
    public async Task AddApiPlatform_SecondIssuerAddedThroughTheHook_IsAuthorizedByRequirePermission(
        string caller, bool customer, string scope, HttpStatusCode expected)
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", customer ? CustomerToken(scope) : TestTokens.ForUser(ApiFactory.NewObjectId(), scope));

        using var response = await client.GetAsync(new Uri("/probe", UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(expected, response.StatusCode, caller);
    }

    [TestMethod]
    public async Task AddApiPlatform_SecondIssuerAddedThroughTheHook_StillRejectsAnonymousCallers()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();

        using var response = await client.GetAsync(new Uri("/probe", UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(TestTokens.ApiSettings);
        builder.AddApiPlatform(authentication =>
        {
            authentication.AddJwtBearer(CustomerScheme, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = CustomerIssuer,
                    ValidAudience = CustomerAudience,
                    IssuerSigningKey = s_customerKey,
                };
            });
            authentication.AddPolicyScheme(IssuerRouter, displayName: null, options => options.ForwardDefaultSelector = context =>
                IssuerOf(context.Request.Headers.Authorization.ToString()) == CustomerIssuer ? CustomerScheme : JwtBearerDefaults.AuthenticationScheme);
            authentication.Services.Configure<AuthenticationOptions>(options => options.DefaultScheme = IssuerRouter);
        });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/probe", () => "ok").RequirePermission(Permission);
        await app.StartAsync(TestContext.CancellationToken);
        return app;
    }

    private static string? IssuerOf(string authorization)
    {
        var token = authorization.StartsWith("Bearer ", StringComparison.Ordinal) ? authorization["Bearer ".Length..] : null;
        return token is not null && new JsonWebTokenHandler().CanReadToken(token) ? new JsonWebToken(token).Issuer : null;
    }

    private static string CustomerToken(string scope) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = CustomerIssuer,
        Audience = CustomerAudience,
        Subject = new ClaimsIdentity([new Claim("oid", ApiFactory.NewObjectId()), new Claim("scp", scope)]),
        Expires = TimeProvider.System.GetUtcNow().UtcDateTime.AddMinutes(5),
        SigningCredentials = new SigningCredentials(s_customerKey, SecurityAlgorithms.HmacSha256),
    });
}
