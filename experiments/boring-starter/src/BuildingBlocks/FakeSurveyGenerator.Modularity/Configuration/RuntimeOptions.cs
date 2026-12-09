using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace FakeSurveyGenerator.Modularity.Configuration;

public interface IRuntimeOptions<out TOptions> where TOptions : class
{
    TOptions CurrentValue { get; }
}

public static class RuntimeSettings
{
    public const string SectionPrefix = "Runtime:";

    public const string TelemetryName = "FakeSurveyGenerator.Configuration";

    public static IHostApplicationBuilder AddRuntimeOptions<TOptions, TValidator>(
        this IHostApplicationBuilder builder, string section, Action<IConfiguration, TOptions> bind)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        ArgumentNullException.ThrowIfNull(bind);
        if (!section.StartsWith(SectionPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Runtime settings live under '{SectionPrefix}'; '{section}' doesn't.", nameof(section));
        }

        builder.Services.AddOptions<TOptions>()
            .Configure<IConfiguration>((options, configuration) => bind(configuration.GetSection(section), options))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
        builder.Services.TryAddSingleton<RuntimeSettingsMetrics>();
        builder.Services.AddSingleton<IRuntimeOptions<TOptions>>(services => new RuntimeOptions<TOptions>(
            section,
            services.GetRequiredService<IConfiguration>(),
            services.GetRequiredService<IOptionsMonitor<TOptions>>(),
            services.GetRequiredService<IOptionsFactory<TOptions>>(),
            services.GetRequiredService<RuntimeSettingsMetrics>(),
            services.GetRequiredService<ILogger<RuntimeOptions<TOptions>>>()));

        builder.Services.AddHostedService<RuntimeOptionsActivator<TOptions>>();
        return builder;
    }
}

internal sealed partial class RuntimeOptions<TOptions> : IRuntimeOptions<TOptions>, IDisposable where TOptions : class
{
    private readonly string _section;
    private readonly IConfiguration _configuration;
    private readonly Lock _gate = new();
    private readonly IOptionsFactory<TOptions> _factory;
    private readonly RuntimeSettingsMetrics _metrics;
    private readonly ILogger _logger;
    private readonly IDisposable _subscription;
    private TOptions _current;
    private string? _processed;

    public RuntimeOptions(
        string section,
        IConfiguration configuration,
        IOptionsMonitor<TOptions> startupValue,
        IOptionsFactory<TOptions> factory,
        RuntimeSettingsMetrics metrics,
        ILogger logger)
    {
        _section = section;
        _configuration = configuration;
        _factory = factory;
        _metrics = metrics;
        _logger = logger;

        _current = startupValue.CurrentValue;
        Reload();
        _subscription = ChangeToken.OnChange(configuration.GetReloadToken, Reload);
    }

    public TOptions CurrentValue => Volatile.Read(ref _current);

    public void Dispose() => _subscription.Dispose();

    private void Reload()
    {
        var content = string.Join('\n', _configuration.GetSection(_section).AsEnumerable()
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}"));
        lock (_gate)
        {
            if (content == _processed)
            {
                return;
            }

            _processed = content;
            Apply();
        }
    }

    private void Apply()
    {
        try
        {
            Volatile.Write(ref _current, _factory.Create(Options.DefaultName));
        }
        catch (OptionsValidationException exception)
        {
            Reject(exception.Failures);
        }
        catch (InvalidOperationException exception)
        {
            Reject([exception.Message]);
        }
    }

    private void Reject(IEnumerable<string> failures)
    {
        _metrics.Rejected(typeof(TOptions).Name);
        LogRejected(_logger, _section, typeof(TOptions).Name, string.Join("; ", failures));
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Runtime setting {Section} rejected; {OptionsType} keeps its last valid value. Fix the value in App Configuration. Errors: {Errors}")]
    private static partial void LogRejected(ILogger logger, string section, string optionsType, string errors);
}

internal sealed class RuntimeOptionsActivator<TOptions>(IServiceProvider services) : IHostedLifecycleService where TOptions : class
{
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        _ = services.GetRequiredService<IRuntimeOptions<TOptions>>();
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

internal sealed class RuntimeSettingsMetrics(IMeterFactory meters)
{
    private readonly Counter<long> _rejected = meters.Create(RuntimeSettings.TelemetryName)
        .CreateCounter<long>("fakesurveygenerator.runtime_settings.rejected", description: "Runtime-setting values rejected by validation; the last valid value stays.");

    public void Rejected(string optionsType) => _rejected.Add(1, new KeyValuePair<string, object?>("options.type", optionsType));
}
