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
using FakeSurveyGenerator.Surveys.Contracts.IntegrationEvents;
using FakeSurveyGenerator.Surveys.Domain.Events;
using FakeSurveyGenerator.Surveys.Features;
using FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;
using FakeSurveyGenerator.Surveys.Features.CreateSurvey;
using FakeSurveyGenerator.Surveys.Features.DeleteSurvey;
using FakeSurveyGenerator.Surveys.Features.GetSurvey;
using FakeSurveyGenerator.Surveys.Features.GetSurveysAudit;
using FakeSurveyGenerator.Surveys.Features.ListSurveys;
using FakeSurveyGenerator.Surveys.Features.RegisterUser;
using FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;
using FakeSurveyGenerator.Surveys.IntegrationEvents.Publishing;
using FakeSurveyGenerator.Surveys.Persistence;

namespace FakeSurveyGenerator.Surveys;

public sealed class SurveysModule : IModule
{
    public string Name => SurveysDbContext.Schema;

    public MessagingDescription Messaging { get; } = new(
        Topic: SurveysDbContext.Schema,
        Publications: [PublishedIntegrationEvent.For(SurveysIntegrationEventsJsonContext.Default.SurveyCreatedV1)],
        Subscriptions: []);

    public IReadOnlyList<string> Permissions => SurveysPermissions.All;

    public IReadOnlyList<string> UserRoles => [SurveysPermissions.Auditor];

    public void AddApi(IHostApplicationBuilder builder)
    {
        AddCore(builder);
        builder.Services.AddScoped<RegisteredUsers>();
        builder.Services.AddScoped<RegisterUserHandler>();
        builder.Services.AddScoped<CreateSurveyHandler>();
        builder.Services.AddScoped<GetSurveyHandler>();
        builder.Services.AddScoped<ListSurveysHandler>();
        builder.Services.AddScoped<DeleteSurveyHandler>();
        builder.AddSurveyAnalysisConfiguration();

        builder.Services.AddValidation();
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, SurveysJsonContext.Default);
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, SurveyAnalysisJsonContext.Default);
        });
    }

    public void MapApi(IEndpointRouteBuilder api)
    {
        var module = api.MapGroup("/surveys").WithTags("Surveys");
        RegisterUserEndpoint.Map(module);
        CreateSurveyEndpoint.Map(module);
        ListSurveysEndpoint.Map(module);
        GetSurveyEndpoint.Map(module);
        DeleteSurveyEndpoint.Map(module);
        AnalyzeSurveyEndpoint.Map(module);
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
        builder.Services.AddDomainEventHandler<SurveyCreated, SurveyCreatedPublisher>();
    }
}
