using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modules;
using FakeSurveyGenerator.SharedKernel;
using FakeSurveyGenerator.Platform.Jobs;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed partial class ConventionRuleTests
{
    [TestMethod]
    public void MessagingDeclarations_AreValidAndCoverEveryHandler()
    {
        _ = ModuleCatalog.Messaging;
        var violations = new List<string>();
        foreach (var module in SolutionAssemblies.InLayer(Layer.Module))
        {
            var declared = SolutionAssemblies.ModuleIn(module)?.Messaging.Subscriptions
                .SelectMany(subscription => subscription.Consumers)
                .Select(consumer => (consumer.HandlerType, consumer.EventType))
                .ToHashSet() ?? [];
            var handled = module.GetTypes()
                .Where(type => type is { IsAbstract: false, IsInterface: false })
                .SelectMany(type => type.GetInterfaces()
                    .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>))
                    .Select(i => (Handler: type, Event: i.GetGenericArguments()[0])));

            foreach (var (handler, eventType) in handled)
            {
                if (!declared.Contains((handler, eventType)))
                {
                    violations.Add($"{SolutionAssemblies.NameOf(module)} has handler {handler.Name} for {eventType.Name}, but no subscription declares it.");
                }
            }
        }

        DependencyRuleTests.AssertNoViolations(violations, "Every integration event handler is declared on a subscription (rule 13).");
    }

    [TestMethod]
    public void IntegrationEvents_AreVersionedContracts()
    {
        var violations = SolutionAssemblies.Layers.Keys
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsInterface: false, IsAbstract: false } && type.IsAssignableTo(typeof(IIntegrationEvent)))
            .SelectMany(type => (string[])[
                .. VersionSuffix().IsMatch(type.Name) ? [] : new[] { $"{type.FullName} must end in a version suffix (V1, V2, ...)" },
                .. SolutionAssemblies.Layers[type.Assembly] == Layer.ModuleContracts ? [] : new[] { $"{type.FullName} must live in a .Contracts project" },
            ])
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Integration events are versioned and live in .Contracts (rule 14).");
    }

    [TestMethod]
    public async Task OptionsClasses_AreValidatedOnStart()
    {
        var options = SolutionAssemblies.Layers.Keys
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsClass && type.Name.EndsWith("Options", StringComparison.Ordinal)
                           && type.GetField("SectionName", BindingFlags.Public | BindingFlags.Static) is not null)
            .ToList();

        Assert.Contains(typeof(Platform.ApiOptions), options);
        var configured = new HashSet<Type>();
        var violations = new List<string>();
        (string Host, string? Job)[] hosts =
        [
            .. TestHosts.Names.Select(host => (host, (string?)null)),
            .. PlatformJobs.Compose(ModuleCatalog.All).Keys.Select(job => ("Worker", (string?)job)),
        ];

        foreach (var (hostName, job) in hosts)
        {
            var composition = job is null ? hostName : $"{hostName} job {job}";
            var validators = new List<StartupValidationProbe>();
            using var host = TestHosts.Build(hostName, job: job, configure: services =>
            {
                var serviceTypes = services.Select(service => service.ServiceType).ToHashSet();
                foreach (var type in options)
                {
                    if (!serviceTypes.Contains(typeof(IConfigureOptions<>).MakeGenericType(type)))
                    {
                        continue;
                    }

                    configured.Add(type);
                    var contract = typeof(IValidateOptions<>).MakeGenericType(type);
                    if (!serviceTypes.Contains(contract))
                    {
                        violations.Add($"{type.FullName} has no registered IValidateOptions<> in {composition} ([OptionsValidator])");
                        continue;
                    }

                    var probe = (StartupValidationProbe)Activator.CreateInstance(typeof(StartupValidationProbe<>).MakeGenericType(type))!;
                    services.AddSingleton(contract, probe);
                    validators.Add(probe);
                }
            });

            if (host.Services.GetService<IAsyncStartupValidator>() is { } startup)
            {
                await startup.ValidateAsync(TestContext.CancellationToken);
            }

            violations.AddRange(validators.Where(probe => !probe.DefaultValidated)
                .Select(probe => $"{probe.OptionsType.FullName} is not validated on start for the default instance in {composition} (use AddOptionsWithValidateOnStart)"));
        }

        violations.AddRange(options.Except(configured)
            .Select(type => $"{type.FullName} has no registered options configuration in any host or job"));
        DependencyRuleTests.AssertNoViolations(violations, "Every options class is validated on start (rule 15).");
    }

    public TestContext TestContext { get; set; } = null!;

    private abstract class StartupValidationProbe
    {
        protected HashSet<string?> ValidatedNames { get; } = new(StringComparer.Ordinal);

        public abstract Type OptionsType { get; }

        public bool DefaultValidated => ValidatedNames.Contains(Options.DefaultName);
    }

    private sealed class StartupValidationProbe<TOptions> : StartupValidationProbe, IValidateOptions<TOptions> where TOptions : class
    {
        public override Type OptionsType => typeof(TOptions);

        public ValidateOptionsResult Validate(string? name, TOptions options)
        {
            ValidatedNames.Add(name);
            return ValidateOptionsResult.Skip;
        }
    }

    // Rule 18 (names): our ActivitySources and Meters are named FakeSurveyGenerator.* (or the host's application name, which is
    // FakeSurveyGenerator.<Host>), and our instruments fakesurveygenerator.*. Tags are checked at run time by MetricTagRecorder.
    [TestMethod]
    public void TelemetryNames_AreUnderTheRootNamespace()
    {
        var root = SolutionAssemblies.RootNamespace;
        var violations = new List<string>();
        var checkedNames = 0;
        foreach (var type in SolutionAssemblies.Layers.Keys.SelectMany(assembly => assembly.GetTypes()).Where(type => !type.ContainsGenericParameters))
        {
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field is { IsLiteral: true, Name: "TelemetryName" } && field.GetRawConstantValue() is string constant && !constant.StartsWith($"{root}.", StringComparison.Ordinal))
                {
                    violations.Add($"{type.FullName}.{field.Name} = '{constant}' is not {root}.*");
                }

                if (field.IsLiteral || !(field.FieldType == typeof(ActivitySource) || field.FieldType == typeof(Meter) || typeof(Instrument).IsAssignableFrom(field.FieldType)))
                {
                    continue;
                }

                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                var (name, expected) = field.GetValue(null) switch
                {
                    ActivitySource source => (source.Name, $"{root}."),
                    Meter meter => (meter.Name, $"{root}."),
                    Instrument instrument => (instrument.Name, $"{root.ToLowerInvariant()}."),
                    _ => (null, ""),
                };
                checkedNames += name is null ? 0 : 1;
                if (name is not null && !name.StartsWith(expected, StringComparison.Ordinal))
                {
                    violations.Add($"{type.FullName}.{field.Name} is named '{name}', not {expected}*");
                }
            }
        }

        Assert.IsGreaterThan(3, checkedNames, "No telemetry fields were found; this rule would pass vacuously.");
        DependencyRuleTests.AssertNoViolations(violations, "Telemetry names are under the root namespace (rule 18).");
    }

    [TestMethod]
    public void FeatureFlags_HaveAnOwnerAndAnUnexpiredRemovalDate()
    {
        var today = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        var flags = SolutionAssemblies.InLayer(Layer.Module)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Name.EndsWith("Features", StringComparison.Ordinal))
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string));

        var violations = flags.SelectMany(field =>
        {
            var name = $"{field.DeclaringType!.Name}.{field.Name}";
            var value = (string)field.GetRawConstantValue()!;
            var attribute = field.GetCustomAttribute<Modularity.Features.FeatureFlagAttribute>();
            if (attribute is null || string.IsNullOrWhiteSpace(attribute.Owner))
            {
                return [$"{name} needs [FeatureFlag(Owner = \"<team>\", RemoveBy = \"yyyy-MM-dd\")]"];
            }

            if (!DateOnly.TryParseExact(attribute.RemoveBy, "yyyy-MM-dd", out var removeBy))
            {
                return [$"{name}: RemoveBy '{attribute.RemoveBy}' is not a yyyy-MM-dd date"];
            }

            return (string[])[
                .. removeBy < today ? new[] { $"{name} ('{value}') was due for removal on {attribute.RemoveBy}: delete the code path, deploy, then delete the flag" } : [],
                .. FlagName().IsMatch(value) ? [] : new[] { $"{name}: '{value}' must be <Module>.<Feature> with no ':'" },
            ];
        }).ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Feature flags carry an owner and a removal date that hasn't passed (rule 16).");
    }

    [TestMethod]
    public void AggregateRoots_AreAuditedOrJustified()
    {
        var violations = SolutionAssemblies.InLayer(Layer.Module)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsAssignableTo(typeof(AggregateRoot)) && !type.IsAbstract)
            .Where(type => !type.IsAssignableTo(typeof(IAuditable))
                           || type.GetCustomAttribute<NotAuditedAttribute>() is { Justification: "" })
            .Select(type => $"{type.FullName} is neither audited nor opted out with a justification")
            .ToList();

        DependencyRuleTests.AssertNoViolations(violations, "Aggregates are audited unless explicitly justified (rule 17).");
    }

    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$")]
    private static partial Regex FlagName();

    [GeneratedRegex(@"V\d+$")]
    private static partial Regex VersionSuffix();
}
