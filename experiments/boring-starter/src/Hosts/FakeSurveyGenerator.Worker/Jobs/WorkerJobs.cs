using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Modularity.Jobs;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Platform.Jobs;

namespace FakeSurveyGenerator.Worker.Jobs;

internal static class WorkerJobs
{
    private const int UnknownJob = 2;

    public static async Task<int> RunAsync(string name, string[] args)
    {
        var jobs = PlatformJobs.Compose(ModuleCatalog.All);
        if (!jobs.TryGetValue(name, out var registration))
        {
            await Console.Error.WriteLineAsync($"Unknown job '{name}'. Jobs: {string.Join(", ", jobs.Keys.Order(StringComparer.Ordinal))}.");
            return UnknownJob;
        }

        using var host = CreateBuilder(registration, args).Build();
        await host.StartAsync();
        try
        {
            await using var scope = host.Services.CreateAsyncScope();
            scope.ServiceProvider.GetService<IActorContext>()?.Use(new Actor(name, ActorType.System));
            var job = scope.ServiceProvider.GetRequiredService<IJob>();
            return await job.RunAsync(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
        }
        finally
        {
            await host.StopAsync();
        }
    }

    public static HostApplicationBuilder CreateBuilder(string name, string[] args) =>
        CreateBuilder(PlatformJobs.Compose(ModuleCatalog.All)[name], args);

    private static HostApplicationBuilder CreateBuilder(WorkerJob registration, string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddCommandLine(args, PlatformJobs.SwitchMappings);
        builder.AddExternalSecrets(builder.Environment.IsDevelopment());
        builder.AddServiceDefaults();
        if (registration.ModuleName is not null)
        {
            builder.AddApplicationCache();
            builder.Services.AddCurrentActor();
            builder.Services.AddOutboxMessaging(ModuleCatalog.Messaging);
        }

        registration.Description.Register(builder);

        return builder;
    }
}
