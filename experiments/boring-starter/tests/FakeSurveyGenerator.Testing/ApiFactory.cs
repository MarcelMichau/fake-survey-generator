using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FakeSurveyGenerator.Testing;

public class ApiFactory(IReadOnlyDictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    public const string TestingEnvironment = "Testing";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment(TestingEnvironment);
        var shared = AppHostSettings.SharedFor(TestingEnvironment).Select(pair => KeyValuePair.Create(pair.Key, (string?)pair.Value));
        foreach (var (key, value) in shared.Concat(TestTokens.ApiSettings).Concat(settings ?? new Dictionary<string, string?>()))
        {
            builder.UseSetting(key, value);
        }
    }

    public HttpClient CreateUserClient(params string[] scopes) => CreateClientWith(TestTokens.ForUser(NewObjectId(), scopes));

    public HttpClient CreateUserClientAs(string objectId, params string[] scopes) => CreateClientWith(TestTokens.ForUser(objectId, scopes));

    public HttpClient CreateUserClientWithProfile(string objectId, string? name, string? email, params string[] scopes) =>
        CreateClientWith(TestTokens.ForUserWithProfile(objectId, name, email, scopes));

    public HttpClient CreateUserClientWithRoles(string objectId, IEnumerable<string> roles, params string[] scopes) =>
        CreateClientWith(TestTokens.ForUserWithRoles(objectId, roles, scopes));

    public HttpClient CreateClientWithToken(string token) => CreateClientWith(token);

    public HttpClient CreateServiceClient(params string[] roles) => CreateClientWith(TestTokens.ForService(NewObjectId(), roles));

    public static string NewObjectId() => Guid.NewGuid().ToString();

    private HttpClient CreateClientWith(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
