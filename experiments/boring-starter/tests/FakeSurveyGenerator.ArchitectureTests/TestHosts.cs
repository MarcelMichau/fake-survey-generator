using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Api;
using FakeSurveyGenerator.MigrationService;
using FakeSurveyGenerator.Testing;
using FakeSurveyGenerator.Worker;
using FakeSurveyGenerator.Worker.Jobs;

namespace FakeSurveyGenerator.ArchitectureTests;

internal static class TestHosts
{
    public static IReadOnlyList<string> Names { get; } = ["Api", "Worker", "MigrationService"];

    private static readonly Dictionary<string, string?> s_fakeWiring = new()
    {
        ["ConnectionStrings:app-db"] = "Server=localhost;Database=unused;Integrated Security=false;User ID=sa;Password=unused;TrustServerCertificate=true",
        ["ConnectionStrings:messaging"] = "Endpoint=sb://localhost;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true",
        ["AzureAd:Instance"] = "https://login.microsoftonline.com/",
        ["AzureAd:TenantId"] = "00000000-0000-0000-0000-000000000001",
        ["AzureAd:ClientId"] = "00000000-0000-0000-0000-000000000002",
        ["AzureAd:Audience"] = "api://unused",
    };

    public static IHost Build(string host, string environment = ApiFactory.TestingEnvironment, string? job = null,
        Action<IServiceCollection>? configure = null)
    {
        var project = $"{SolutionAssemblies.RootNamespace}.{host}";
        var contentRoot = Path.Combine(SolutionAssemblies.RepositoryRoot.FullName, "src", "Hosts", project);
        string[] args =
        [
            $"--applicationName={project}", $"--environment={environment}", $"--contentRoot={contentRoot}",
            .. AppHostSettings.SharedFor(environment).Select(setting => $"--{setting.Key}={setting.Value}"),
            .. s_fakeWiring.Select(setting => $"--{setting.Key}={setting.Value}"),
            .. job switch
            {
                "audit-erase" => new[] { "--actor=unused" },
                "dlq-replay" => new[] { "--subscription=unused/unused" },
                _ => Array.Empty<string>(),
            },
        ];

        if (host == "Api")
        {
            var api = ApiHost.CreateBuilder(args);
            configure?.Invoke(api.Services);
            return api.Build();
        }

        var builder = (host, job) switch
        {
            ("Worker", null) => WorkerHost.CreateBuilder(args),
            ("Worker", _) => WorkerJobs.CreateBuilder(job, args),
            ("MigrationService", null) => MigrationServiceHost.CreateBuilder(args),
            _ => throw new ArgumentException($"Unknown host '{host}'.", nameof(host)),
        };
        configure?.Invoke(builder.Services);
        return builder.Build();
    }
}
