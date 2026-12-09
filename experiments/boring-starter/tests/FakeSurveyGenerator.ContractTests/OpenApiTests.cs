using System.Net;
using System.Text.Json.Nodes;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ContractTests;

[TestClass]
public sealed class OpenApiTests
{
    // The API registers its DbContexts at startup but never connects while serving the document.
    private const string UnusedSqlConnection = "Server=localhost;Database=unused;User ID=unused;Password=unused;TrustServerCertificate=true";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task OpenApiDocument_MatchesTheCommittedDocument()
    {
        await using var api = new ApiFactory(new Dictionary<string, string?>
        {
            ["Api:Docs:Enabled"] = "true",
            ["ConnectionStrings:app-db"] = UnusedSqlConnection,
        });
        using var client = api.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var document = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken))!;
        Snapshots.AssertMatches("openapi/v1.json", document, "OpenAPI document");
    }
}
