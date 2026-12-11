using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class DelegatedOnlyPermissionTests
{
    private const string Permission = "Probe.Read";
    private const string Role = "Probe.Auditor";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("/users-only", "user with the scope", HttpStatusCode.OK)]
    [DataRow("/users-only", "service with the app role", HttpStatusCode.Forbidden)]
    [DataRow("/users-only", "user with another scope", HttpStatusCode.Forbidden)]
    [DataRow("/users-only-with-role", "user with the scope and role", HttpStatusCode.OK)]
    [DataRow("/users-only-with-role", "user with the scope", HttpStatusCode.Forbidden)]
    [DataRow("/users-only-with-role", "service with the app role", HttpStatusCode.Forbidden)]
    [DataRow("/everyone", "user with the scope", HttpStatusCode.OK)]
    [DataRow("/everyone", "service with the app role", HttpStatusCode.OK)]
    public async Task RequirePermission_DelegatedOnly_AdmitsUsersAndRefusesServices(string path, string caller, HttpStatusCode expected)
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create(caller switch
        {
            "user with the scope" => TestCaller.User(Permission),
            "user with the scope and role" => TestCaller.User(Permission) with { UserRoles = [Role] },
            "user with another scope" => TestCaller.User("Unrelated.Permission"),
            "service with the app role" => TestCaller.Service(Permissions.AppRoleFor(Permission)),
            _ => throw new ArgumentOutOfRangeException(nameof(caller), caller, null),
        }));

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(expected, response.StatusCode, $"{caller} on {path}");
    }

    private async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(TestTokens.ApiSettings);
        builder.AddApiPlatform();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/users-only", () => "ok").RequirePermission(Permission, delegatedOnly: true);
        app.MapGet("/users-only-with-role", () => "ok").RequirePermission(Permission, Role, delegatedOnly: true);
        app.MapGet("/everyone", () => "ok").RequirePermission(Permission);
        await app.StartAsync(TestContext.CancellationToken);
        return app;
    }
}
