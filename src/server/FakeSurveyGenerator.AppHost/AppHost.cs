using CommunityToolkit.Aspire.Hosting.Dapr;
using FakeSurveyGenerator.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

var tailnetHost = builder.Configuration["Tailnet:Host"]?.Trim() is { Length: > 0 } host ? host : null;

var database = builder.AddSqlServer("sql-server")
    .WithImageRegistry("mcr.microsoft.com")
    .WithImage("mssql/azure-sql-db-server")
    .WithImageSHA256("a3591ad6a6b0e47e768de141cd211c0bef2bf0b739cec0ff21b777894d6b411a")
    .WithDataVolume()
    .AddDatabase("database");

var cache = builder.AddRedis("cache")
    .WithRedisInsight(redisInsight =>
    {
        if (tailnetHost is not null)
        {
            redisInsight.WithHostPort(Tailnet.RedisInsightPort);
        }
    });

if (tailnetHost is not null)
{
    cache.WithUrls(context => context.Urls.Add(new ResourceUrlAnnotation
    {
        Url = $"https://{tailnetHost}:{Tailnet.RedisInsightPort}/",
        DisplayText = "Manage (Insights) (tailnet)",
        DisplayOrder = 1000
    }));
}

var api = builder.AddDotnetProject("api", "../FakeSurveyGenerator.Api/FakeSurveyGenerator.Api.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithReference(cache)
    .WaitFor(cache)
    .WithHttpHealthCheck("health/live")
    .WithHttpHealthCheck("health/ready")
    .WithExternalHttpEndpoints()
    .WithTailnetUrls(tailnetHost)
    .WithDaprSidecar(options =>
    {
        options.WithOptions(new DaprSidecarOptions
        {
            ResourcesPaths = ["../../../dapr/components"],
            PlacementHostAddress = "",
            SchedulerHostAddress = ""
        });
    });

builder.AddDotnetProject("worker", "../FakeSurveyGenerator.Worker/FakeSurveyGenerator.Worker.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithReference(cache)
    .WaitFor(cache);

#pragma warning disable ASPIRECERTIFICATES001
builder.AddViteApp("ui", "../../client/ui")
    .WithHttpsDeveloperCertificate()
    .WithDeveloperCertificateTrust(true)
    .WithReference(api)
    .WaitFor(api)
    .WithHttpsEndpoint(port: 3000, isProxied: false)
    .WithHttpHealthCheck()
    .WithTailnetUrls(tailnetHost);
#pragma warning restore ASPIRECERTIFICATES001

builder.Build().Run();
