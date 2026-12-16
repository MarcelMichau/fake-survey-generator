using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FakeSurveyGenerator.Modularity.Jobs;

public interface IJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}

[Flags]
public enum JobAccess
{
    None = 0,

    Database = 1,

    AuditRetention = 2,

    AuditErase = 4,

    ServiceBus = 8,
}

public sealed class JobDescription
{
    private readonly Action<IHostApplicationBuilder> _register;

    private JobDescription(string name, string? schedule, JobAccess access, Action<IHostApplicationBuilder> register)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Schedule = schedule;
        Access = access;
        _register = register;
    }

    public string Name { get; }

    public string? Schedule { get; }

    public JobAccess Access { get; }

    public IReadOnlyList<string> ExternalServices { get; private init; } = [];

    public static JobDescription For<TJob>(
        string name, string? schedule, JobAccess access, Action<IHostApplicationBuilder> configure,
        Func<IServiceProvider, TJob>? factory = null, IReadOnlyList<string>? externalServices = null) where TJob : class, IJob
    {
        ArgumentNullException.ThrowIfNull(configure);
        return new JobDescription(name, schedule, access, builder =>
        {
            configure(builder);
            if (factory is null)
            {
                builder.Services.AddScoped<IJob, TJob>();
            }
            else
            {
                builder.Services.AddScoped<IJob>(factory);
            }
        }) { ExternalServices = externalServices?.ToArray() ?? [] };
    }

    public void Register(IHostApplicationBuilder builder) => _register(builder);
}
