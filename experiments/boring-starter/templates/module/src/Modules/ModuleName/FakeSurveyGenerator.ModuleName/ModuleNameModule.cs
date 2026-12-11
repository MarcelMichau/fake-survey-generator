using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.ModuleName.Contracts;
using FakeSurveyGenerator.ModuleName.Features.GetModuleNameAudit;
#if (withExample)
using FakeSurveyGenerator.ModuleName.Features;
using FakeSurveyGenerator.ModuleName.Features.CreateModuleNameItem;
using FakeSurveyGenerator.ModuleName.Features.GetModuleNameItem;
#endif
using FakeSurveyGenerator.ModuleName.Persistence;

namespace FakeSurveyGenerator.ModuleName;

public sealed class ModuleNameModule : IModule
{
    public string Name => ModuleNameDbContext.Schema;

    public MessagingDescription Messaging { get; } = new(Topic: ModuleNameDbContext.Schema, Publications: [], Subscriptions: []);

    public IReadOnlyList<string> Permissions => ModuleNamePermissions.All;

    public IReadOnlyList<string> UserRoles => ModuleNameRoles.All;

    public void AddApi(IHostApplicationBuilder builder)
    {
        AddCore(builder);
#if (withExample)
        builder.Services.AddScoped<CreateModuleNameItemHandler>();
        builder.Services.AddScoped<GetModuleNameItemHandler>();

        builder.Services.AddValidation();
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, ModuleNameJsonContext.Default));
#endif
    }

    public void MapApi(IEndpointRouteBuilder api)
    {
        var module = api.MapGroup("/modulename").WithTags("ModuleName");
#if (withExample)
        CreateModuleNameItemEndpoint.Map(module);
        GetModuleNameItemEndpoint.Map(module);
#endif
        GetModuleNameAuditEndpoint.Map(module);
    }

    public void AddWorker(IHostApplicationBuilder builder)
    {
        AddCore(builder);
        builder.Services.AddOutboxRelay<ModuleNameDbContext>(Messaging);
    }

    public void AddMigrations(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddModuleDbContext<ModuleNameDbContext>(ModuleNameDbContext.Schema);
        builder.AddMigrations<ModuleNameDbContext>();
    }

    private static void AddCore(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<ModuleNameOptions>().BindConfiguration(ModuleNameOptions.SectionName).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ModuleNameOptions>, ModuleNameOptionsValidator>();
        builder.AddModuleDbContext<ModuleNameDbContext>(ModuleNameDbContext.Schema);
    }
}
