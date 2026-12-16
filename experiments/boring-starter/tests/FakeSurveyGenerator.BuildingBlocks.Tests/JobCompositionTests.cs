using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Jobs;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Platform.Jobs;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class JobCompositionTests
{
    [TestMethod]
    [DataRow("smoke-test", "platform")]
    [DataRow("send-invoices", "billing")]
    public void Compose_RejectsDuplicateNamesAndIdentifiesTheirOwners(string name, string firstOwner)
    {
        var job = JobDescription.For<ExampleJob>(name, schedule: null, JobAccess.None,
            _ => throw new InvalidOperationException("Catalog composition must not run job setup."));
        IModule[] modules = firstOwner == "platform"
            ? [new ExampleModule("orders", [job])]
            : [new ExampleModule(firstOwner, [job]), new ExampleModule("orders", [job])];

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => PlatformJobs.Compose(modules));
        Assert.AreEqual($"Duplicate Worker job '{name}' declared by '{firstOwner}' and 'orders'.", exception.Message);
    }

    [TestMethod]
    public void ExternalServices_MergeCallersAndRejectAmbiguousDeclarations()
    {
        var api = new ExampleModule("a", []) { ExternalServices = [new("rates", UseInApi: true)] };
        var worker = new ExampleModule("b", []) { ExternalServices = [new("rates", UseInWorker: true)] };
        Assert.AreEqual(new ExternalHttpService("rates", true, true), ExternalServices.Compose([api, worker]).Single());
        var conflict = worker with { ExternalServices = [new("rates", RequiresSecrets: true)] };
        Assert.ThrowsExactly<InvalidOperationException>(() => ExternalServices.Compose([api, conflict]));
        Assert.ThrowsExactly<InvalidOperationException>(() => ExternalServices.Compose(
            [api with { ExternalServices = [new("rates"), new("rates")] }]));
        Assert.ThrowsExactly<InvalidOperationException>(() => ExternalServices.Compose(
            [api with { ExternalServices = [new("invalid name")] }]));
        var job = JobDescription.For<ExampleJob>("update", null, JobAccess.None, _ => { }, externalServices: ["rates"]);
        Assert.ThrowsExactly<InvalidOperationException>(() => ExternalServices.Compose([api, new ExampleModule("c", [job])]));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("http://example.org")]
    [DataRow("https://name@example.org")]
    [DataRow("https://example.org/path")]
    [DataRow("https://example.org/?key=private")]
    public void ExternalServices_InvalidOrigin_DoesNotEchoTheUrl(string? url)
    {
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => ExternalServices.Origin("rates", url));
        StringAssert.Contains(error.Message, "ExternalServices:rates:Url");
        Assert.DoesNotContain("example.org", error.Message);
    }

    private sealed class ExampleJob : IJob
    {
        public Task<int> RunAsync(CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed record ExampleModule(string Name, IReadOnlyList<JobDescription> Jobs) : IModule
    {
        public IReadOnlyList<ExternalHttpService> ExternalServices { get; init; } = [];
        public MessagingDescription Messaging => throw new NotSupportedException();
        public IReadOnlyList<string> Permissions => [];
        public void AddApi(IHostApplicationBuilder builder) => throw new NotSupportedException();
        public void MapApi(IEndpointRouteBuilder api) => throw new NotSupportedException();
        public void AddWorker(IHostApplicationBuilder builder) => throw new NotSupportedException();
        public void AddMigrations(IHostApplicationBuilder builder) => throw new NotSupportedException();
    }
}
