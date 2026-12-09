using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Modularity.Configuration;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class RuntimeOptionsTests
{
    private const string Section = "Runtime:Tests:Throttle";

    [TestMethod]
    public async Task CurrentValue_ValidRefresh_ReplacesTheValue()
    {
        using var host = await StartAsync(new() { [$"{Section}:Limit"] = "5" });

        Refresh(host, "7");

        Assert.AreEqual(7, Current(host).Limit);
    }

    [TestMethod]
    public async Task CurrentValue_InvalidRefresh_KeepsTheLastValidValueWarnsAndCounts()
    {
        using var host = await StartAsync(new() { [$"{Section}:Limit"] = "5" });
        using var rejected = new MetricCollector<long>(host.Services.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>(),
            RuntimeSettings.TelemetryName, "fakesurveygenerator.runtime_settings.rejected");

        Refresh(host, "500");
        Refresh(host, "lots");

        Assert.AreEqual(5, Current(host).Limit);
        Assert.HasCount(2, rejected.GetMeasurementSnapshot());
        Assert.AreEqual(nameof(ThrottleRuntimeOptions), rejected.LastMeasurement!.Tags["options.type"]);
        var warnings = host.Services.GetFakeLogCollector().GetSnapshot().Where(record => record.Level == LogLevel.Warning).ToList();
        Assert.HasCount(2, warnings);
        Assert.Contains(Section, warnings[0].Message);
        Assert.DoesNotContain("500", warnings[0].Message, "Rejections name the setting, never its value.");

        Refresh(host, "9");

        Assert.AreEqual(9, Current(host).Limit);
    }

    [TestMethod]
    public async Task CurrentValue_NoKeys_CodeDefault()
    {
        using var host = await StartAsync([]);

        Assert.AreEqual(ThrottleRuntimeOptions.DefaultLimit, Current(host).Limit);
    }

    [TestMethod]
    public async Task Start_InvalidValue_FailsTheHost() =>
        await Assert.ThrowsExactlyAsync<OptionsValidationException>(() => StartAsync(new() { [$"{Section}:Limit"] = "0" }));

    [TestMethod]
    public void AddRuntimeOptions_SectionOutsideRuntime_Throws()
    {
        var builder = Host.CreateApplicationBuilder();

        Assert.ThrowsExactly<ArgumentException>(() => builder.AddRuntimeOptions<ThrottleRuntimeOptions, ThrottleRuntimeOptionsValidator>("Tests:Throttle", static (section, options) => section.Bind(options)));
    }

    private static async Task<IHost> StartAsync(Dictionary<string, string?> settings)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Logging.ClearProviders().AddFakeLogging();
        builder.AddRuntimeOptions<ThrottleRuntimeOptions, ThrottleRuntimeOptionsValidator>(Section, static (section, options) => section.Bind(options));

        var host = builder.Build();
        try
        {
            await host.StartAsync();
            return host;
        }
        catch
        {
            host.Dispose();
            throw;
        }
    }

    private static void Refresh(IHost host, string limit)
    {
        var configuration = (IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>();
        configuration[$"{Section}:Limit"] = limit;
        configuration.Reload();
    }

    private static ThrottleRuntimeOptions Current(IHost host) =>
        host.Services.GetRequiredService<IRuntimeOptions<ThrottleRuntimeOptions>>().CurrentValue;
}

public sealed class ThrottleRuntimeOptions
{
    public const int DefaultLimit = 10;

    [Range(1, 100)]
    public int Limit { get; set; } = DefaultLimit;
}

[OptionsValidator]
public sealed partial class ThrottleRuntimeOptionsValidator : IValidateOptions<ThrottleRuntimeOptions>;
