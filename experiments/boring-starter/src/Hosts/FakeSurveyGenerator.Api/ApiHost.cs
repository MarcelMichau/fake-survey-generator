using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform;

namespace FakeSurveyGenerator.Api;

internal static class ApiHost
{
    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.AddExternalSecrets(builder.Environment.IsDevelopment());
        builder.AddServiceDefaults();
        builder.AddApiPlatform(CustomerIdentity.SplitByIssuer(builder.Configuration));
        builder.Services.AddOutboxMessaging(ModuleCatalog.Messaging);
        builder.AddClientConfig();

        foreach (var module in ModuleCatalog.All)
        {
            module.AddApi(builder);
        }

        return builder;
    }
}
