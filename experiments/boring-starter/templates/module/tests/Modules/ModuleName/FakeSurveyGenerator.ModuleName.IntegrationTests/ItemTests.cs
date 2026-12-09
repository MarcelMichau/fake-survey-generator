using System.Net;
using System.Net.Http.Json;
using FakeSurveyGenerator.ModuleName.Contracts;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ModuleName.IntegrationTests;

[TestClass]
public sealed class ItemTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Ct => TestContext.CancellationToken;

    [TestMethod]
    public async Task CreateItem_NewName_Returns201WithLocationAndETag()
    {
        using var writer = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Write);
        var name = $"Item {Guid.NewGuid()}";

        using var response = await writer.CreateItemAsync($"  {name} ", Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.Created, response);
        var item = (await response.Content.ReadFromJsonAsync<ItemDto>(Ct))!;
        Assert.AreEqual(name, item.Name);
        Assert.AreEqual($"/v1/modulename/items/{item.Id}", response.Headers.Location!.OriginalString);
        Assert.IsNotNull(response.Headers.ETag);
    }

    [TestMethod]
    public async Task GetItem_AfterCreate_ReturnsItWithTheSameETag()
    {
        using var writer = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Write);
        using var reader = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Read);
        using var created = await writer.CreateItemAsync($"Item {Guid.NewGuid()}", Ct);
        var item = (await created.Content.ReadFromJsonAsync<ItemDto>(Ct))!;

        using var response = await reader.GetAsync(new Uri($"/v1/modulename/items/{item.Id}", UriKind.Relative), Ct);

        await HttpAssert.StatusAsync(HttpStatusCode.OK, response);
        Assert.AreEqual(item, await response.Content.ReadFromJsonAsync<ItemDto>(Ct));
        Assert.AreEqual(created.Headers.ETag, response.Headers.ETag);
    }

    [TestMethod]
    public async Task CreateItem_NameTaken_Returns409()
    {
        using var writer = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Write);
        var name = $"Item {Guid.NewGuid()}";
        using var first = await writer.CreateItemAsync(name, Ct);

        using var second = await writer.CreateItemAsync(name, Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.Conflict, "modulename.item.name-taken", second);
    }

    [TestMethod]
    public async Task CreateItem_EmptyName_Returns400()
    {
        using var writer = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Write);

        using var response = await writer.CreateItemAsync("", Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.BadRequest, code: null, response);
    }

    [TestMethod]
    public async Task GetItem_Unknown_Returns404()
    {
        using var reader = ModuleNameApi.Api.CreateUserClient(ModuleNamePermissions.Read);

        using var response = await reader.GetAsync(new Uri($"/v1/modulename/items/{Guid.NewGuid()}", UriKind.Relative), Ct);

        await HttpAssert.ProblemAsync(HttpStatusCode.NotFound, "item.not-found", response);
    }
}
