using System.Net;
using System.Text.Json;
using FakeSurveyGenerator.ModuleName.Contracts;
using FakeSurveyGenerator.Testing;
#if (withExample)
using System.Net.Http.Json;
#endif

namespace FakeSurveyGenerator.ModuleName.IntegrationTests;

[TestClass]
public sealed class AuditAndAuthorizationTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public async Task ModuleNameEndpoints_AuthorizationMatrix_HoldsForUsersAndServices()
    {
        var failures = await AuthorizationMatrix.RunAsync(ModuleNameApi.Api, "/modulename/", Ct);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public async Task GetAudit_AuditPermission_ReturnsAPage()
    {
        using var auditor = ModuleNameApi.Api.CreateClient(TestCaller.User(ModuleNamePermissions.AuditRead) with { UserRoles = [ModuleNameRoles.Auditor] });

        using var response = await auditor.GetAsync(new Uri($"/v1/modulename/audit?entityId={Guid.NewGuid()}", UriKind.Relative), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
        var page = JsonElement.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.AreEqual(0, page.GetProperty("items").GetArrayLength());
        Assert.AreEqual(JsonValueKind.Null, page.GetProperty("nextCursor").ValueKind);
    }

    [TestMethod]
    public async Task GetAudit_DataPermissionsOnly_Returns403()
    {
        using var reader = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Read, ModuleNamePermissions.Write);

        using var response = await reader.GetAsync(new Uri("/v1/modulename/audit", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, code: null, response);
    }

    [TestMethod]
    public async Task GetAudit_AuditScopeWithoutAuditorRole_Returns403()
    {
        using var user = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.AuditRead);

        using var response = await user.GetAsync(new Uri("/v1/modulename/audit", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, code: null, response);
    }

    [TestMethod]
    [DataRow("limit=0", "limit")]
    [DataRow("limit=101", "limit")]
    [DataRow("cursor=not-a-cursor", "cursor")]
    public async Task GetAudit_BadPaging_Returns400WithTheField(string query, string field)
    {
        using var auditor = ModuleNameApi.Api.CreateClient(TestCaller.User(ModuleNamePermissions.AuditRead) with { UserRoles = [ModuleNameRoles.Auditor] });

        using var response = await auditor.GetAsync(new Uri($"/v1/modulename/audit?{query}", UriKind.Relative), Ct);

        var problem = await HttpAssert.ProblemAsync(HttpStatusCode.BadRequest, code: null, response);
        Assert.IsTrue(problem.GetProperty("errors").TryGetProperty(field, out _), problem.ToString());
    }
#if (withExample)

    [TestMethod]
    public async Task GetAudit_AfterCreatingAnItem_ReturnsTheCreatedEntryForThatItem()
    {
        using var writer = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Write);
        using var auditor = ModuleNameApi.Api.CreateClient(TestCaller.User(ModuleNamePermissions.AuditRead) with { UserRoles = [ModuleNameRoles.Auditor] });
        using var created = await writer.CreateItemAsync("First", Ct);
        var item = (await created.Content.ReadFromJsonAsync<ItemDto>(Ct))!;

        using var response = await auditor.GetAsync(new Uri($"/v1/modulename/audit?entityType=ModuleNameItem&entityId={item.Id}", UriKind.Relative), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
        var entry = JsonElement.Parse(await response.Content.ReadAsStringAsync(Ct)).GetProperty("items").EnumerateArray().Single();
        Assert.AreEqual("modulename.item.created", entry.GetProperty("action").GetString());
        Assert.AreEqual(item.Id.ToString(), entry.GetProperty("entityId").GetString());
    }
#endif
}
