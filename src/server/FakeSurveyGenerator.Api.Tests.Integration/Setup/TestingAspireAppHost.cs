extern alias AppHost;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Redis;
using Aspire.Hosting.Testing;
using AppHostProject = AppHost::Projects.FakeSurveyGenerator_AppHost;

namespace FakeSurveyGenerator.Api.Tests.Integration.Setup;

public sealed class TestingAspireAppHost()
    : DistributedApplicationFactory(typeof(AppHostProject))
{
    public DistributedApplication? App { get; private set; }

    protected override void OnBuilt(DistributedApplication application)
    {
        App = application;
    }

    protected override void OnBuilding(DistributedApplicationBuilder appBuilder)
    {
        ConfigureResourcesForIntegrationTests(appBuilder);
    }

    internal static void ConfigureResourcesForIntegrationTests(IDistributedApplicationBuilder appBuilder)
    {
        var sqlServer = appBuilder.Resources.FirstOrDefault(r => r.Name == "sql-server");
        if (sqlServer is not null)
        {
            var volumeAnnotation = sqlServer.Annotations
                .OfType<ContainerMountAnnotation>()
                .FirstOrDefault(a => a.Type == ContainerMountType.Volume);

            if (volumeAnnotation is not null)
                sqlServer.Annotations.Remove(volumeAnnotation);
        }

        var resourcesToSkip = appBuilder.Resources
            .Where(r => r is ProjectResource or DotnetProjectResource or RedisInsightResource or JavaScriptInstallerResource
                || r.Name == "ui")
            .ToList();

        foreach (var resource in resourcesToSkip)
            resource.Annotations.Add(new ExplicitStartupAnnotation());
    }
}
