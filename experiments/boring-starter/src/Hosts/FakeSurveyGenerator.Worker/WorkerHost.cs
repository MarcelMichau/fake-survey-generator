using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Platform.Features;

namespace FakeSurveyGenerator.Worker;

internal static class WorkerHost
{
    public static HostApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.AddExternalSecrets(builder.Environment.IsDevelopment());
        builder.AddServiceDefaults();
        builder.AddFeatureFlags();
        builder.AddApplicationCache();
        builder.AddServiceBusMessaging(ModuleCatalog.Messaging);

        foreach (var module in ModuleCatalog.All)
        {
            module.AddWorker(builder);
        }

        return builder;
    }
}
