using System.Net;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public sealed class IssuerSplitTests
{
    private static ApiFactory? s_api;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    private static ApiFactory Api => s_api ?? throw new InvalidOperationException("The class fixture didn't start.");

    [ClassInitialize]
    public static void Start(TestContext context) =>
        s_api = new ApiFactory(SurveysApi.SqlSettings.Concat(TestTokens.CustomerIdentitySettings).ToDictionary());

    [ClassCleanup]
    public static async Task StopAsync()
    {
        if (s_api is not null)
        {
            await s_api.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task CustomerUserToken_IsAuthenticated()
    {
        using var client = Api.CreateClientWithToken(TestTokens.ForCustomer(ApiFactory.NewObjectId(), [], SurveysPermissions.Read));

        using var response = await client.GetAsync(new Uri("/v1/surveys", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-not-registered", response);
    }

    [TestMethod]
    public async Task CustomerAppOnlyToken_Returns401()
    {
        using var client = Api.CreateClientWithToken(
            TestTokens.ForCustomer(ApiFactory.NewObjectId(), [Modularity.Permissions.AppRoleFor(SurveysPermissions.AuditRead)]));

        using var response = await client.GetAsync(new Uri($"/v1/surveys/audit?entityId={Guid.NewGuid()}", UriKind.Relative), Ct);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task WorkforceUserToken_Returns401()
    {
        using var client = Api.CreateUserClient(SurveysPermissions.Read);

        using var response = await client.GetAsync(new Uri("/v1/surveys", UriKind.Relative), Ct);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task WorkforceServiceToken_IsAccepted()
    {
        using var client = Api.CreateServiceClient(Modularity.Permissions.AppRoleFor(SurveysPermissions.AuditRead));

        using var response = await client.GetAsync(new Uri($"/v1/surveys/audit?entityId={Guid.NewGuid()}", UriKind.Relative), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
    }

    [TestMethod]
    public async Task CustomerAuditor_ReadsTheAuditTrail()
    {
        using var client = Api.CreateClientWithToken(
            TestTokens.ForCustomer(ApiFactory.NewObjectId(), [SurveysPermissions.Auditor], SurveysPermissions.AuditRead));

        using var response = await client.GetAsync(new Uri($"/v1/surveys/audit?entityId={Guid.NewGuid()}", UriKind.Relative), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
    }

    [TestMethod]
    public async Task CustomerUserWithoutTheAuditorRole_Returns403OnTheAuditTrail()
    {
        using var client = Api.CreateClientWithToken(TestTokens.ForCustomer(ApiFactory.NewObjectId(), [], SurveysPermissions.AuditRead));

        using var response = await client.GetAsync(new Uri("/v1/surveys/audit", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, code: null, response);
    }
}
