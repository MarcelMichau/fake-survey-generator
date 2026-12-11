using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using FakeSurveyGenerator.Testing;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class AuthorizationMatrixPathTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("/items/{id:int}")]
    [DataRow("/items/{id:long}")]
    [DataRow("/items/{id:min(5)}")]
    [DataRow("/items/{id:range(2,10)}")]
    [DataRow("/items/{id:guid}")]
    [DataRow("/items/{id}")]
    [DataRow("/flags/{on:bool}")]
    [DataRow("/days/{day:datetime}")]
    [DataRow("/names/{name:alpha}")]
    [DataRow("/v{version:apiVersion}/items/{id:int}/lines/{line:guid}")]
    public async Task PathFor_ConstrainedRoute_ReachesTheEndpoint(string pattern)
    {
        await using var app = await StartAsync(pattern);
        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Single();
        using var client = app.GetTestClient();

        var path = AuthorizationMatrix.PathFor(endpoint, app.Services);
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{pattern} -> {path}");
    }

    [TestMethod]
    public async Task PathFor_NoSampleValueFits_SaysWhichParameter()
    {
        await using var app = await StartAsync("/codes/{code:regex(^zz-\\d{{3}}$)}");
        var endpoint = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Single();

        var error = Assert.ThrowsExactly<InvalidOperationException>(() => AuthorizationMatrix.PathFor(endpoint, app.Services));

        StringAssert.Contains(error.Message, "'code'");
    }

    private async Task<WebApplication> StartAsync(string pattern)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRouting();
        builder.Services.AddApiVersioning();
        var app = builder.Build();
        app.MapGet(pattern, () => "ok");
        await app.StartAsync(TestContext.CancellationToken);
        return app;
    }
}
