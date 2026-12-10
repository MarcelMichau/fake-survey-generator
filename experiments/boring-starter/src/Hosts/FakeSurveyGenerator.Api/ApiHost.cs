using System.Text.Json.Serialization;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform;

namespace FakeSurveyGenerator.Api;

internal static class ApiHost
{
    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.AddServiceDefaults();
        builder.AddApiPlatform();
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
        builder.Services.AddOutboxMessaging(ModuleCatalog.Messaging);
        builder.AddClientConfig();

        foreach (var module in ModuleCatalog.All)
        {
            module.AddApi(builder);
        }

        return builder;
    }
}
