using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform.Persistence;

namespace FakeSurveyGenerator.MigrationService;

internal static class MigrationServiceHost
{
    public static HostApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.AddServiceDefaults();
        builder.AddPlatformMigrations();
        builder.Services.AddHostedService<MigrationRunner>();

        foreach (var module in ModuleCatalog.All)
        {
            module.AddMigrations(builder);
        }

        return builder;
    }
}
