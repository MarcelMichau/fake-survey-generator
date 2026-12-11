using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Surveys.Contracts;
using FakeSurveyGenerator.Surveys.Features.GetSurveysAudit;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys;

public sealed class SurveysModule : IModule
{
    public string Name => SurveysDbContext.Schema;

    public MessagingDescription Messaging { get; } = new(Topic: SurveysDbContext.Schema, Publications: [], Subscriptions: []);

    public IReadOnlyList<string> Permissions => SurveysPermissions.All;

    public IReadOnlyList<string> UserRoles => SurveysRoles.All;

    public void AddApi(IHostApplicationBuilder builder)
    {
        AddCore(builder);
    }

    public void MapApi(IEndpointRouteBuilder api)
    {
        var module = api.MapGroup("/surveys").WithTags("Surveys");
        GetSurveysAuditEndpoint.Map(module);
    }

    public void AddWorker(IHostApplicationBuilder builder)
    {
        AddCore(builder);
        builder.Services.AddOutboxRelay<SurveysDbContext>(Messaging);
    }

    public void AddMigrations(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddModuleDbContext<SurveysDbContext>(SurveysDbContext.Schema);
        builder.AddMigrations<SurveysDbContext>();
    }

    private static void AddCore(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<SurveysOptions>().BindConfiguration(SurveysOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<SurveysOptions>, SurveysOptionsValidator>();
        builder.AddModuleDbContext<SurveysDbContext>(SurveysDbContext.Schema);
    }
}
