using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public sealed class RegistrationTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public async Task Register_NewUser_Returns201WithTheProfileFromTheToken()
    {
        using var caller = SurveyCaller.New(SurveysApi.Api, "Ada Lovelace", "ada@example.test");

        using var response = await caller.RegisterAsync(Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.Created, response);
        var user = (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!;
        Assert.AreEqual("Ada Lovelace", user.DisplayName);
        Assert.AreEqual("ada@example.test", user.EmailAddress);
        Assert.AreEqual(caller.ObjectId, user.ExternalUserId);
        Assert.IsGreaterThan(0, user.Id);
        var audit = await SurveysDatabase.AuditForAsync(nameof(User), user.Id);
        Assert.AreEqual("surveys.user.created", audit.Single().Action);
        StringAssert.Contains(audit.Single().Changes, "\"property\":\"EmailAddress\",\"changed\":true");
        Assert.DoesNotContain("ada@example.test", audit.Single().Changes);
    }

    [TestMethod]
    public async Task Register_AgainWithANewKey_Returns200WithTheSameUser()
    {
        using var caller = SurveyCaller.New(SurveysApi.Api);
        using var first = await caller.RegisterAsync(Ct);
        var registered = (await first.Content.ReadFromJsonAsync<UserDto>(Ct))!;

        using var second = await caller.RegisterAsync(Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, second);
        Assert.AreEqual(registered, await second.Content.ReadFromJsonAsync<UserDto>(Ct));
    }

    [TestMethod]
    public async Task Register_Concurrently_CreatesOneUser()
    {
        using var caller = SurveyCaller.New(SurveysApi.Api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => caller.RegisterAsync(Ct)));

        try
        {
            Assert.IsTrue(responses.All(response => response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK),
                string.Join(", ", responses.Select(response => (int)response.StatusCode)));
            var ids = await Task.WhenAll(responses.Select(async response => (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id));
            Assert.AreEqual(1, ids.Distinct().Count());
            Assert.AreEqual(1, await SurveysDatabase.QueryAsync(db => db.Users.CountAsync(user => user.ExternalUserId == NonEmptyString.Restore(caller.ObjectId), Ct)));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [TestMethod]
    [DataRow(null, "someone@example.test", "Display name cannot be empty.")]
    [DataRow("Someone", null, "Email address cannot be empty.")]
    public async Task Register_IncompleteProfileClaims_Returns422AndSavesNothing(string? name, string? email, string detail)
    {
        using var caller = SurveyCaller.New(SurveysApi.Api, name, email);

        using var response = await caller.RegisterAsync(Ct);

        var problem = await HttpAssert.ProblemAsync(HttpStatusCode.UnprocessableEntity, "surveys.empty-text", response);
        Assert.AreEqual(detail, problem.GetProperty("detail").GetString());
        Assert.AreEqual(0, await SurveysDatabase.QueryAsync(db => db.Users.CountAsync(user => user.ExternalUserId == NonEmptyString.Restore(caller.ObjectId), Ct)));
    }

    [TestMethod]
    public async Task Register_ServiceCaller_Returns403()
    {
        using var service = SurveysApi.Api.CreateServiceClient(Permissions(SurveysPermissions.Write));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/surveys/registration");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        using var response = await service.SendAsync(request, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-required", response);
    }

    [TestMethod]
    public async Task Register_ReadOnlyScope_Returns403()
    {
        using var reader = SurveysApi.Api.CreateClient(TestCaller.User(SurveysPermissions.Read) with { Claims = [new("name", "Reader"), new("email", "reader@example.test")] });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/surveys/registration");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        using var response = await reader.SendAsync(request, Ct);

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static string Permissions(string permission) => Modularity.Permissions.AppRoleFor(permission);
}
