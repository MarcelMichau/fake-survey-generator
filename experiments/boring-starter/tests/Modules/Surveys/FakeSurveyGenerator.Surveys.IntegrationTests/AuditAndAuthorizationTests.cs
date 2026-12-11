using System.Net;
using System.Text.Json;
using FakeSurveyGenerator.Modularity.Idempotency;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public sealed class AuditAndAuthorizationTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public async Task SurveysEndpoints_AuthorizationMatrix_HoldsForUsersAndServices()
    {
        var failures = await AuthorizationMatrix.RunAsync(SurveysApi.Api, "/surveys", RegisteredAsync, Ct);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public async Task GetAudit_AuditPermission_ReturnsAPage()
    {
        using var auditor = SurveysApi.Api.CreateClient(TestCaller.User(SurveysPermissions.AuditRead) with { UserRoles = [SurveysRoles.Auditor] });

        using var response = await auditor.GetAsync(new Uri($"/v1/surveys/audit?entityId={Guid.NewGuid()}", UriKind.Relative), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
        var page = JsonElement.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.AreEqual(0, page.GetProperty("items").GetArrayLength());
        Assert.AreEqual(JsonValueKind.Null, page.GetProperty("nextCursor").ValueKind);
    }

    [TestMethod]
    public async Task GetAudit_DataPermissionsOnly_Returns403()
    {
        using var reader = SurveysApi.Api.CreateUserClient(SurveysPermissions.Read, SurveysPermissions.Write);

        using var response = await reader.GetAsync(new Uri("/v1/surveys/audit", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, code: null, response);
    }

    [TestMethod]
    public async Task GetAudit_AuditScopeWithoutAuditorRole_Returns403()
    {
        using var user = SurveysApi.Api.CreateUserClient(SurveysPermissions.AuditRead);

        using var response = await user.GetAsync(new Uri("/v1/surveys/audit", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, code: null, response);
    }

    [TestMethod]
    [DataRow("limit=0", "limit")]
    [DataRow("limit=101", "limit")]
    [DataRow("cursor=not-a-cursor", "cursor")]
    public async Task GetAudit_BadPaging_Returns400WithTheField(string query, string field)
    {
        using var auditor = SurveysApi.Api.CreateClient(TestCaller.User(SurveysPermissions.AuditRead) with { UserRoles = [SurveysRoles.Auditor] });

        using var response = await auditor.GetAsync(new Uri($"/v1/surveys/audit?{query}", UriKind.Relative), Ct);

        var problem = await HttpAssert.ProblemAsync(HttpStatusCode.BadRequest, code: null, response);
        Assert.IsTrue(problem.GetProperty("errors").TryGetProperty(field, out _), problem.ToString());
    }

    private static async Task<TestCaller> RegisteredAsync(TestCaller caller, CancellationToken ct)
    {
        if (caller.Scopes.Count == 0)
        {
            return caller;
        }

        var registrant = TestCaller.User(SurveysPermissions.Write) with
        {
            ObjectId = caller.ObjectId,
            Claims = [new("name", "Matrix User"), new("email", "matrix.user@example.test")],
        };
        using var client = SurveysApi.Api.CreateClient(registrant);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/surveys/registration");
        request.Headers.Add(IdempotencyEndpoints.HeaderName, Guid.NewGuid().ToString());
        using var response = await client.SendAsync(request, ct);
        await HttpAssert.StatusAsync(HttpStatusCode.Created, response);
        return caller;
    }
}
