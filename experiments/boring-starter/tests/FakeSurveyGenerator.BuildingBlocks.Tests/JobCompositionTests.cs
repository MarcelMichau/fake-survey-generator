using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Jobs;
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

    private sealed class ExampleJob : IJob
    {
        public Task<int> RunAsync(CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private sealed record ExampleModule(string Name, IReadOnlyList<JobDescription> Jobs) : IModule
    {
        public MessagingDescription Messaging => throw new NotSupportedException();
        public IReadOnlyList<string> Permissions => [];
        public void AddApi(IHostApplicationBuilder builder) => throw new NotSupportedException();
        public void MapApi(IEndpointRouteBuilder api) => throw new NotSupportedException();
        public void AddWorker(IHostApplicationBuilder builder) => throw new NotSupportedException();
        public void AddMigrations(IHostApplicationBuilder builder) => throw new NotSupportedException();
    }
}
