using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.Surveys.IntegrationTests;

[TestClass]
public sealed class SurveyLifecycleTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public async Task Create_RegisteredUser_Returns201WithLocationETagAndConservedVotes()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var before = TimeProvider.System.GetUtcNow();

        using var response = await owner.CreateAsync(NewSurvey.TabsOrSpaces(1_000), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.Created, response);
        var survey = (await response.Content.ReadFromJsonAsync<SurveyDto>(Ct))!;
        Assert.AreEqual($"/v1/surveys/{survey.Id}", response.Headers.Location!.OriginalString);
        Assert.IsNotNull(response.Headers.ETag);
        Assert.AreEqual(1_000, survey.Options.Sum(option => option.NumberOfVotes));
        Assert.IsFalse(survey.IsRigged);
        Assert.IsTrue(survey.CreatedOn >= before.AddSeconds(-1) && survey.CreatedOn <= TimeProvider.System.GetUtcNow().AddSeconds(1));
    }

    [TestMethod]
    public async Task Create_PreferredVotesForOneOption_LeavesTheRestUnassigned()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);

        var (survey, _) = await owner.CreatedAsync(new NewSurvey("Best editor?", 30, "Developers", [new("Vim", 20), new("Emacs")]), Ct);

        Assert.AreEqual(20, survey.Options[0].NumberOfVotes);
        Assert.AreEqual(0, survey.Options[1].NumberOfVotes);
        Assert.IsTrue(survey.IsRigged);
    }

    [TestMethod]
    public async Task Create_PersistsTheSurveyCreatedV1OutboxPayloadAndAuditEntry()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);

        var (survey, _) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(42), Ct);

        var message = (await SurveysDatabase.OutboxForAsync(survey.Id)).Single();
        Assert.AreEqual("surveys.survey-created.v1", message.Type);
        Assert.AreEqual(owner.ObjectId, message.InitiatedBy);
        var payload = JsonElement.Parse(message.Payload);
        Assert.AreEqual(survey.Id, payload.GetProperty("surveyId").GetInt32());
        Assert.AreEqual(42, payload.GetProperty("numberOfRespondents").GetInt32());
        Assert.AreEqual(2, payload.GetProperty("numberOfOptions").GetInt32());
        Assert.AreEqual(survey.CreatedOn, payload.GetProperty("createdOn").GetDateTimeOffset());
        Assert.IsFalse(payload.TryGetProperty("topic", out _), "The event carries no survey wording.");

        var audit = (await SurveysDatabase.AuditForAsync(nameof(Survey), survey.Id)).Single();
        Assert.AreEqual("surveys.survey.created", audit.Action);
        Assert.AreEqual(owner.ObjectId, audit.ActorId);
        Assert.DoesNotContain(survey.Topic, audit.Changes);
    }

    [TestMethod]
    public async Task Create_ReplayedIdempotencyKey_ReturnsTheSameSurveyAndPublishesOnce()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var key = Guid.NewGuid().ToString();
        var draft = NewSurvey.TabsOrSpaces(500);

        using var first = await owner.CreateAsync(draft, key, Ct);
        using var replay = await owner.CreateAsync(draft, key, Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.Created, replay);
        Assert.AreEqual("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        Assert.AreEqual(await first.Content.ReadAsStringAsync(Ct), await replay.Content.ReadAsStringAsync(Ct));
        Assert.AreEqual(first.Headers.ETag, replay.Headers.ETag);
        Assert.AreEqual(first.Headers.Location, replay.Headers.Location);
        Assert.AreEqual(1, await SurveysDatabase.SurveyCountForAsync(owner.ObjectId));
        var survey = (await first.Content.ReadFromJsonAsync<SurveyDto>(Ct))!;
        Assert.HasCount(1, await SurveysDatabase.OutboxForAsync(survey.Id));
    }

    [TestMethod]
    public async Task Create_ReusedKeyForADifferentSurvey_Returns422()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var key = Guid.NewGuid().ToString();
        using var first = await owner.CreateAsync(NewSurvey.TabsOrSpaces(), key, Ct);

        using var second = await owner.CreateAsync(NewSurvey.TabsOrSpaces(), key, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.UnprocessableEntity, "idempotency.key-reused", second);
    }

    [TestMethod]
    public async Task Create_WithoutIdempotencyKey_Returns400()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);

        using var response = await owner.Http.PostAsJsonAsync("/v1/surveys", NewSurvey.TabsOrSpaces(), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.BadRequest, "idempotency.key-required", response);
    }

    [TestMethod]
    [DataRow("Tabs", "  TABS ")]
    [DataRow("Option with votes", "option with votes")]
    public async Task Create_DuplicateOptionIgnoringCaseAndWhitespace_Returns422AndWritesNothing(string first, string second)
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);

        using var response = await owner.CreateAsync(new NewSurvey("Duplicates?", 10, "Developers", [new(first), new(second, 5)]), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.UnprocessableEntity, "surveys.duplicate-option", response);
        Assert.AreEqual(0, await SurveysDatabase.SurveyCountForAsync(owner.ObjectId));
        Assert.AreEqual(0, await SurveysDatabase.QueryAsync(db => db.AuditEntries.CountAsync(entry => entry.ActorId == owner.ObjectId && entry.EntityType == nameof(Survey), Ct)));
    }

    [TestMethod]
    public async Task Create_TotalPreferredVotesAboveRespondents_Returns422()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);

        using var response = await owner.CreateAsync(new NewSurvey("Rigged?", 100, "Developers", [new("A", 60), new("B", 50)]), Ct);

        var problem = await HttpAssert.ProblemAsync(HttpStatusCode.UnprocessableEntity, "surveys.total-preferred-votes-exceed-respondents", response);
        Assert.AreEqual("Total preferred number of votes: 110 is higher than the number of respondents: 100", problem.GetProperty("detail").GetString());
    }

    [TestMethod]
    [DataRow(0, 2, 10, "NumberOfRespondents")]
    [DataRow(1_000_001, 2, 10, "NumberOfRespondents")]
    [DataRow(10, 101, 10, "SurveyOptions")]
    [DataRow(10, 0, 10, "SurveyOptions")]
    [DataRow(10, 2, 251, "SurveyTopic")]
    [DataRow(10, 2, 0, "SurveyTopic")]
    public async Task Create_OutsideTheInputLimits_Returns400WithTheField(int respondents, int options, int topicLength, string field)
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var draft = new NewSurvey(new string('t', topicLength), respondents, "Developers", [.. Enumerable.Range(1, options).Select(i => new NewOption($"Option {i}"))]);

        using var response = await owner.CreateAsync(draft, Ct);

        var problem = await HttpAssert.ProblemAsync(HttpStatusCode.BadRequest, code: null, response);
        Assert.IsTrue(problem.GetProperty("errors").EnumerateObject().Any(error => error.Name.Equals(field, StringComparison.OrdinalIgnoreCase)), problem.ToString());
    }

    [TestMethod]
    public async Task Create_AtTheInputLimits_IsAccepted()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var draft = new NewSurvey(new string('t', 250), 1_000_000, new string('r', 250),
            [.. Enumerable.Range(1, 100).Select(i => new NewOption($"{i} {new string('o', 240)}"))]);

        var (survey, _) = await owner.CreatedAsync(draft, Ct);

        Assert.HasCount(100, survey.Options);
        Assert.AreEqual(1_000_000, survey.Options.Sum(option => option.NumberOfVotes));
    }

    [TestMethod]
    public async Task Create_UnregisteredUser_Returns403()
    {
        using var stranger = SurveyCaller.New(SurveysApi.Api);

        using var response = await stranger.CreateAsync(NewSurvey.TabsOrSpaces(), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-not-registered", response);
    }

    [TestMethod]
    public async Task Get_Owner_ReturnsTheSurveyWithTheCreateETag()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (created, etag) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);

        using var response = await owner.GetAsync(created.Id, Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
        var survey = (await response.Content.ReadFromJsonAsync<SurveyDto>(Ct))!;
        Assert.AreEqual(created.Id, survey.Id);
        Assert.AreEqual(created.CreatedOn, survey.CreatedOn);
        CollectionAssert.AreEqual(created.Options, survey.Options);
        Assert.AreEqual(etag, ETagValues.Of(response));
    }

    [TestMethod]
    public async Task Get_AnotherUsersSurvey_LooksTheSameAsAMissingOne()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        using var other = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (survey, _) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);

        using var foreign = await other.GetAsync(survey.Id, Ct);
        using var missing = await other.GetAsync(int.MaxValue, Ct);

        var foreignProblem = await HttpAssert.ProblemAsync(HttpStatusCode.NotFound, "survey.not-found", foreign);
        var missingProblem = await HttpAssert.ProblemAsync(HttpStatusCode.NotFound, "survey.not-found", missing);
        Assert.AreEqual(missingProblem.GetProperty("title").GetString(), foreignProblem.GetProperty("title").GetString());
    }

    [TestMethod]
    public async Task List_ReturnsOnlyTheCallersSurveysNewestFirstWithWinnersAndETags()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        using var other = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (older, olderETag) = await owner.CreatedAsync(new NewSurvey("Older", 30, "Developers", [new("Vim", 20), new("Emacs")]), Ct);
        var (newer, _) = await owner.CreatedAsync(new NewSurvey("Newer", 10, "Developers", [new("Tie A", 5), new("Tie B", 5)]), Ct);
        await other.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);

        var listed = await owner.ListedAsync(Ct);

        CollectionAssert.AreEqual(new[] { newer.Id, older.Id }, listed.Select(survey => survey.Id).ToArray());
        Assert.AreEqual("Tie A", listed[0].WinningOption);
        Assert.AreEqual(5, listed[0].WinningOptionNumberOfVotes);
        Assert.AreEqual("Vim", listed[1].WinningOption);
        Assert.AreEqual(20, listed[1].WinningOptionNumberOfVotes);
        Assert.AreEqual(2, listed[1].NumberOfOptions);
        Assert.AreEqual(olderETag, listed[1].ETag);
        Assert.HasCount(1, await other.ListedAsync(Ct));
    }

    [TestMethod]
    public async Task Delete_WithTheListedETag_Returns204AndTheSurveyIsGone()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (survey, _) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);
        var listed = (await owner.ListedAsync(Ct)).Single(item => item.Id == survey.Id);

        using var deleted = await owner.DeleteAsync(survey.Id, listed.ETag, Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.NoContent, deleted);
        using var after = await owner.GetAsync(survey.Id, Ct);
        await HttpAssert.ProblemAsync(HttpStatusCode.NotFound, "survey.not-found", after);
        Assert.IsEmpty(await owner.ListedAsync(Ct));
        Assert.AreEqual("surveys.survey.deleted", (await SurveysDatabase.AuditForAsync(nameof(Survey), survey.Id)).Last().Action);
    }

    [TestMethod]
    public async Task Delete_WithoutIfMatch_Returns428()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (survey, _) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);

        using var response = await owner.DeleteAsync(survey.Id, null, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.PreconditionRequired, "concurrency.if-match-required", response);
    }

    [TestMethod]
    [DataRow("\"AAAAAAAAAAA=\"")]
    [DataRow("not-an-etag")]
    public async Task Delete_WithAStaleOrMalformedETag_Returns412AndKeepsTheSurvey(string ifMatch)
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (survey, _) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);

        using var response = await owner.DeleteAsync(survey.Id, ifMatch, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.PreconditionFailed, "survey.precondition-failed", response);
        Assert.AreEqual(1, await SurveysDatabase.SurveyCountForAsync(owner.ObjectId));
    }

    [TestMethod]
    public async Task Delete_AfterAConcurrentChange_Returns412()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (survey, etag) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);
        await SurveysDatabase.QueryAsync(db => db.Database.ExecuteSqlAsync($"UPDATE surveys.Surveys SET NumberOfRespondents = NumberOfRespondents WHERE Id = {survey.Id}", Ct));

        using var response = await owner.DeleteAsync(survey.Id, etag, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.PreconditionFailed, "survey.precondition-failed", response);
        Assert.AreEqual(1, await SurveysDatabase.SurveyCountForAsync(owner.ObjectId));
    }

    [TestMethod]
    public async Task Delete_AnotherUsersSurvey_Returns404AndKeepsIt()
    {
        using var owner = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        using var other = await SurveyCaller.RegisteredAsync(SurveysApi.Api, Ct);
        var (survey, etag) = await owner.CreatedAsync(NewSurvey.TabsOrSpaces(), Ct);

        using var response = await other.DeleteAsync(survey.Id, etag, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.NotFound, "survey.not-found", response);
        using var stillThere = await owner.GetAsync(survey.Id, Ct);
        await HttpAssert.StatusAsync(HttpStatusCode.OK, stillThere);
    }

    [TestMethod]
    public async Task ReadsAndDeletes_UnregisteredOrServiceCaller_Return403()
    {
        using var stranger = SurveyCaller.New(SurveysApi.Api);
        using var service = SurveysApi.Api.CreateServiceClient(Modularity.Permissions.AppRoleFor(Contracts.SurveysPermissions.Read));

        using var list = await stranger.ListAsync(Ct);
        using var get = await stranger.GetAsync(1, Ct);
        using var delete = await stranger.DeleteAsync(1, "\"AAAAAAAAAAA=\"", Ct);
        using var serviceList = await service.GetAsync(new Uri("/v1/surveys", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-not-registered", list);
        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-not-registered", get);
        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-not-registered", delete);
        await HttpAssert.ProblemAsync(HttpStatusCode.Forbidden, "surveys.user-required", serviceList);
    }
}
