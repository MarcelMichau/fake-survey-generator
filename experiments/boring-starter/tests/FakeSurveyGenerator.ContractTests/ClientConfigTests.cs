using System.Net;
using System.Text.Json.Nodes;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ContractTests;

[TestClass]
public sealed class ClientConfigTests
{
    private const string UnusedSqlConnection = "Server=localhost;Database=unused;User ID=unused;Password=unused;TrustServerCertificate=true";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ClientConfig_WithoutAnIdentityRegistration_UsesDevelopmentTokensAnonymously()
    {
        var config = await GetClientConfigAsync(new Dictionary<string, string?>());

        Assert.AreEqual("devToken", config["identityMode"]!.GetValue<string>());
        Assert.IsNull(config["msal"]);
    }

    [TestMethod]
    public async Task ClientConfig_WithAnIdentityRegistration_DescribesTheMsalSignIn()
    {
        var config = await GetClientConfigAsync(new Dictionary<string, string?>
        {
            ["Client:Identity:ClientId"] = "11111111-1111-1111-1111-111111111111",
            ["Client:Identity:Authority"] = "https://login.microsoftonline.com/22222222-2222-2222-2222-222222222222",
            ["Client:Identity:Scopes:0"] = "api://fakesurveygenerator-api-dev/Surveys.Read",
            ["Client:Identity:Scopes:1"] = "api://fakesurveygenerator-api-dev/Surveys.Write",
        });

        Assert.AreEqual("msal", config["identityMode"]!.GetValue<string>());
        var msal = config["msal"]!;
        Assert.AreEqual("11111111-1111-1111-1111-111111111111", msal["clientId"]!.GetValue<string>());
        Assert.AreEqual("https://login.microsoftonline.com/22222222-2222-2222-2222-222222222222", msal["authority"]!.GetValue<string>());
        Assert.AreEqual(
            "api://fakesurveygenerator-api-dev/Surveys.Read api://fakesurveygenerator-api-dev/Surveys.Write",
            string.Join(' ', msal["scopes"]!.AsArray().Select(scope => scope!.GetValue<string>())));
    }

    private async Task<JsonNode> GetClientConfigAsync(Dictionary<string, string?> settings)
    {
        settings["ConnectionStrings:app-db"] = UnusedSqlConnection;
        await using var api = new ApiFactory(settings);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(new Uri("/client-config.json", UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken))!;
    }
}
