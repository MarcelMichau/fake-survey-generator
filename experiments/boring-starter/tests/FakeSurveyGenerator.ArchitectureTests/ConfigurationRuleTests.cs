using System.Reflection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Caching.Hybrid;
using FakeSurveyGenerator.Modularity.Configuration;
using FakeSurveyGenerator.Modularity.Jobs;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.Platform;
using FakeSurveyGenerator.Platform.Jobs;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class ConfigurationRuleTests
{
    private const string RuntimeOptionsSuffix = "RuntimeOptions";

    [TestMethod]
    public void SharedSettings_KeyAlsoInAHostsAppSettings_NeverHappens()
    {
        var shared = SharedKeys().ToList();
        var violations = HostSettingsFiles()
            .SelectMany(file => Keys(file).Select(key => (Key: key, File: file)))
            .Join(shared, host => host.Key, sharedKey => sharedKey.Key, (host, sharedKey) =>
                $"{sharedKey.Key} is in the AppHost's {sharedKey.Where} and in {Relative(host.File)}: keep it in one place " +
                "(the AppHost's SharedSettings when more than one host reads it, otherwise the host's appsettings)", StringComparer.OrdinalIgnoreCase)
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "A key is a host setting or a shared setting, never both (rule 22).");
    }

    [TestMethod]
    public void SharedSettings_OverlayForAnUnknownEnvironment_NeverHappens()
    {
        var violations = AppHostConfiguration().GetSection(SharedSettings.SectionName).GetSection(SharedSettings.EnvironmentsKey).GetChildren()
            .Where(overlay => !SharedSettings.EnvironmentNames.Contains(overlay.Key, StringComparer.Ordinal))
            .Select(overlay => $"SharedSettings:{SharedSettings.EnvironmentsKey}:{overlay.Key} is not an app environment " +
                               $"({string.Join(", ", SharedSettings.EnvironmentNames)})")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Shared-settings overlays are named after an app environment (rule 22).");
    }

    [TestMethod]
    public void RuntimeSettings_OutsideDevelopmentAndTestingFiles_NeverHappen()
    {
        string[] allowed = ["appsettings.Development.json", "appsettings.Testing.json"];
        var violations = HostSettingsFiles()
            .Where(file => !allowed.Contains(file.Name, StringComparer.Ordinal))
            .SelectMany(file => Keys(file).Select(key => (Key: key, Where: Relative(file))))
            .Concat(SharedKeys().Select(shared => shared with { Where = $"the AppHost's {shared.Where}" }))
            .Where(setting => setting.Key.StartsWith(RuntimeSettings.SectionPrefix, StringComparison.OrdinalIgnoreCase))
            .Select(setting => $"{setting.Where} sets {setting.Key}: runtime settings live in App Configuration (people own them); " +
                               "files may only set them in appsettings.Development.json or appsettings.Testing.json")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Runtime settings come only from App Configuration in Azure (rule 22).");
    }

    [TestMethod]
    public void RuntimeOptions_RegisteredWithTheHelperAndReadOnlyThroughIRuntimeOptions()
    {
        var runtimeOptions = SolutionAssemblies.Layers.Keys
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsGenericTypeDefinition: false } && type.Name.EndsWith(RuntimeOptionsSuffix, StringComparison.Ordinal))
            .ToList();

        var hosts = TestHosts.Names.Select(host => TestHosts.Build(host)).ToList();
        try
        {
            var violations = runtimeOptions
                .Where(type => !hosts.Any(host => host.Services.GetService(typeof(IRuntimeOptions<>).MakeGenericType(type)) is not null))
                .Select(type => $"{type.FullName} is not registered with builder.AddRuntimeOptions<{type.Name}, {type.Name}Validator>(\"Runtime:...\", static (section, options) => section.Bind(options))")
                .Concat(OptionsInterfaceParameters()
                    .Select(use => $"{use.Member} takes {use.Parameter}: read a runtime setting through IRuntimeOptions<{use.Options.Name}>.CurrentValue"))
                .ToList();

            DependencyRuleTests.AssertNoViolations(violations, "Runtime settings are registered with AddRuntimeOptions and read through IRuntimeOptions<T> (rule 22).");
        }
        finally
        {
            hosts.ForEach(host => host.Dispose());
        }
    }

    // Each host starts in each Azure environment: its appsettings.{Env}.json and the AppHost's shared settings bind and pass
    // validation (ValidateOnStart), with fake wiring in place of what provisioning produces.
    [TestMethod]
    [DynamicData(nameof(AzureHostEnvironments))]
    public async Task Host_AzureEnvironmentSettings_PassStartupValidation(string host, string environment)
    {
        using var built = TestHosts.Build(host, environment);

        await built.Services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.CancellationToken);
    }

    public static IEnumerable<object[]> AzureHostEnvironments() =>
        TestHosts.Names.SelectMany(host => new object[][] { [host, "Dev"], [host, "Prod"] });

    // The Worker's job mode starts in each Azure environment too (one Container Apps Job per job). dlq-replay and
    // audit-erase also need their command-line arguments, given at start.
    public static IEnumerable<object[]> AzureJobEnvironments() =>
        PlatformJobs.Compose(ModuleCatalog.All).Keys.SelectMany(job => new object[][] { [job, "Dev"], [job, "Prod"] });

    [TestMethod]
    [DynamicData(nameof(AzureJobEnvironments))]
    public async Task Job_AzureEnvironmentSettings_PassStartupValidation(string job, string environment)
    {
        using var built = TestHosts.Build("Worker", environment, job);
        if (PlatformJobs.Compose(ModuleCatalog.All)[job].ModuleName is not null)
        {
            await using var scope = built.Services.CreateAsyncScope();
            _ = scope.ServiceProvider.GetRequiredService<HybridCache>();
            _ = scope.ServiceProvider.GetRequiredService<IJob>();
        }

        await built.Services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public void ExternalServices_HaveOriginsAndValidJobReferences()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(SolutionAssemblies.RepositoryRoot.FullName, "src", "Hosts",
                $"{SolutionAssemblies.RootNamespace}.AppHost", "appsettings.json")).Build();
        foreach (var service in ExternalServices.Compose(ModuleCatalog.All))
        {
            _ = ExternalServices.Origin(service.Name, configuration[$"ExternalServices:{service.Name}:Url"]);
        }
    }

    public TestContext TestContext { get; set; } = null!;

    private static IEnumerable<(string Member, string Parameter, Type Options)> OptionsInterfaceParameters()
    {
        Type[] interfaces = [typeof(IOptions<>), typeof(IOptionsMonitor<>), typeof(IOptionsSnapshot<>)];
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        return SolutionAssemblies.Layers.Keys
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetConstructors(All).Cast<MethodBase>().Concat(type.GetMethods(All)))
            .SelectMany(member => member.GetParameters().Select(parameter => (Member: member, parameter.ParameterType)))
            .Where(use => use.ParameterType.IsGenericType
                          && interfaces.Contains(use.ParameterType.GetGenericTypeDefinition())
                          && use.ParameterType.GetGenericArguments()[0] is { IsGenericParameter: false } options
                          && options.Name.EndsWith(RuntimeOptionsSuffix, StringComparison.Ordinal))
            .Select(use =>
            {
                var options = use.ParameterType.GetGenericArguments()[0];
                var name = use.ParameterType.Name[..use.ParameterType.Name.IndexOf('`', StringComparison.Ordinal)];
                return ($"{use.Member.DeclaringType!.FullName}.{use.Member.Name}", $"{name}<{options.Name}>", options);
            });
    }

    private static IConfiguration AppHostConfiguration() =>
        new ConfigurationBuilder().AddJsonFile(
            Path.Combine(SolutionAssemblies.RepositoryRoot.FullName, "src", "Hosts", $"{SolutionAssemblies.RootNamespace}.AppHost", "appsettings.json"),
            optional: false, reloadOnChange: false).Build();

    private static IEnumerable<(string Key, string Where)> SharedKeys()
    {
        var overlays = $"{SharedSettings.EnvironmentsKey}{ConfigurationPath.KeyDelimiter}";
        foreach (var (key, value) in AppHostConfiguration().GetSection(SharedSettings.SectionName).AsEnumerable(makePathsRelative: true))
        {
            if (value is null)
            {
                continue;
            }

            if (!key.StartsWith(overlays, StringComparison.OrdinalIgnoreCase))
            {
                yield return (key, SharedSettings.SectionName);
                continue;
            }

            var environmentAndKey = key[overlays.Length..];
            var separator = environmentAndKey.IndexOf(ConfigurationPath.KeyDelimiter, StringComparison.Ordinal);
            if (separator > 0)
            {
                yield return (environmentAndKey[(separator + 1)..], $"{SharedSettings.SectionName}:{overlays}{environmentAndKey[..separator]}");
            }
        }
    }

    private static IEnumerable<FileInfo> HostSettingsFiles() =>
        TestHosts.Names.SelectMany(host => new DirectoryInfo(Path.Combine(SolutionAssemblies.RepositoryRoot.FullName, "src", "Hosts", $"{SolutionAssemblies.RootNamespace}.{host}"))
            .EnumerateFiles("appsettings*.json"));

    private static IEnumerable<string> Keys(FileInfo file) =>
        new ConfigurationBuilder().AddJsonFile(file.FullName, optional: false, reloadOnChange: false).Build()
            .AsEnumerable()
            .Where(pair => pair.Value is not null)
            .Select(pair => pair.Key);

    private static string Relative(FileInfo file) => Path.GetRelativePath(SolutionAssemblies.RepositoryRoot.FullName, file.FullName);
}
