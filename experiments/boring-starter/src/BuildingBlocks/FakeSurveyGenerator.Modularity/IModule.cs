using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Jobs;

namespace FakeSurveyGenerator.Modularity;

public interface IModule
{
    string Name { get; }

    MessagingDescription Messaging { get; }

    IReadOnlyList<string> Permissions { get; }

    IReadOnlyList<string> UserRoles => [];

    IReadOnlyList<JobDescription> Jobs => [];

    IReadOnlyList<ExternalHttpService> ExternalServices => [];

    void AddApi(IHostApplicationBuilder builder);

    void MapApi(IEndpointRouteBuilder api);

    void AddWorker(IHostApplicationBuilder builder);

    void AddMigrations(IHostApplicationBuilder builder);
}
