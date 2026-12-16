using System.Reflection;
using ArchUnitNET.Fluent;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace FakeSurveyGenerator.ArchitectureTests;

[TestClass]
public sealed class DependencyRuleTests
{
    [TestMethod]
    public void SolutionAssemblies_Loaded_AreClassifiedByLayer()
    {
        var hosts = SolutionAssemblies.InLayer(Layer.Host).Select(SolutionAssemblies.NameOf).ToList();
        CollectionAssert.IsSubsetOf(
            new[] { $"{SolutionAssemblies.RootNamespace}.Api", $"{SolutionAssemblies.RootNamespace}.Worker", $"{SolutionAssemblies.RootNamespace}.MigrationService" },
            hosts);

        var buildingBlocks = SolutionAssemblies.InLayer(Layer.BuildingBlock).Select(SolutionAssemblies.NameOf).ToList();
        CollectionAssert.IsSubsetOf(
            new[] { $"{SolutionAssemblies.RootNamespace}.SharedKernel", $"{SolutionAssemblies.RootNamespace}.Messaging", $"{SolutionAssemblies.RootNamespace}.Modularity" },
            buildingBlocks);

        Assert.AreEqual(1, SolutionAssemblies.InLayer(Layer.ServiceDefaults).Count());
        Assert.AreEqual(1, SolutionAssemblies.InLayer(Layer.ModuleCatalog).Count());
        Assert.AreEqual(1, SolutionAssemblies.InLayer(Layer.Platform).Count());
    }

    [TestMethod]
    public void Hosts_ReferencedBySolutionAssembly_NeverHappens()
    {
        var violations = SolutionAssemblies.Layers.Keys
            .SelectMany(assembly => ReferencedLayers(assembly)
                .Where(reference => reference.Layer == Layer.Host)
                .Select(reference => $"{SolutionAssemblies.NameOf(assembly)} references host {reference.Name}"))
            .ToList();

        AssertNoViolations(violations, "Nothing may reference a host (rule 1).");
    }

    [TestMethod]
    public void Hosts_References_OnlyBuildingBlocksThePlatformTheCatalogAndServiceDefaults()
    {
        Layer[] allowed = [Layer.BuildingBlock, Layer.Platform, Layer.ModuleCatalog, Layer.ModuleContracts, Layer.ServiceDefaults];
        var violations = SolutionAssemblies.InLayer(Layer.Host)
            .SelectMany(host => ReferencedLayers(host)
                .Where(reference => !allowed.Contains(reference.Layer))
                .Select(reference => $"{SolutionAssemblies.NameOf(host)} references {reference.Name} ({reference.Layer})"))
            .ToList();

        AssertNoViolations(violations, "Hosts may reference building blocks, the platform, the module catalog and the service defaults only (rule 1).");
    }

    [TestMethod]
    public void ServiceDefaults_ReferencedByNonHost_NeverHappens()
    {
        var violations = SolutionAssemblies.Layers
            .Where(pair => pair.Value is not Layer.Host)
            .SelectMany(pair => ReferencedLayers(pair.Key)
                .Where(reference => reference.Layer == Layer.ServiceDefaults)
                .Select(reference => $"{SolutionAssemblies.NameOf(pair.Key)} references {reference.Name}"))
            .ToList();

        AssertNoViolations(violations, "Only hosts may reference the service defaults (rule 20).");
    }

    [TestMethod]
    public void Platform_ReferencedByNonHost_NeverHappens()
    {
        var violations = SolutionAssemblies.Layers
            .Where(pair => pair.Value is not Layer.Host)
            .SelectMany(pair => ReferencedLayers(pair.Key)
                .Where(reference => reference.Layer == Layer.Platform)
                .Select(reference => $"{SolutionAssemblies.NameOf(pair.Key)} references {reference.Name}: use FakeSurveyGenerator.Modularity"))
            .ToList();

        AssertNoViolations(violations, "Only hosts may reference FakeSurveyGenerator.Platform (rule 20).");
    }

    [TestMethod]
    public void ModuleCatalog_ReferencedByNonHost_NeverHappens()
    {
        var violations = SolutionAssemblies.Layers
            .Where(pair => pair.Value is not Layer.Host)
            .SelectMany(pair => ReferencedLayers(pair.Key)
                .Where(reference => reference.Layer == Layer.ModuleCatalog)
                .Select(reference => $"{SolutionAssemblies.NameOf(pair.Key)} references {reference.Name}"))
            .ToList();

        AssertNoViolations(violations, "Only hosts may reference the module catalog (rule 20).");
    }

    [TestMethod]
    public void Modules_ReferenceOtherModuleImplementation_NeverHappens()
    {
        var violations = SolutionAssemblies.Layers
            .Where(pair => pair.Value is Layer.Module or Layer.ModuleContracts)
            .SelectMany(pair => ReferencedLayers(pair.Key)
                .Where(reference => reference.Layer == Layer.Module)
                .Select(reference => $"{SolutionAssemblies.NameOf(pair.Key)} references module implementation {reference.Name}"))
            .ToList();

        AssertNoViolations(violations, "Modules talk through other modules' .Contracts only (rule 2).");
    }

    [TestMethod]
    public void Contracts_References_OnlyBclAndSharedKernel()
    {
        var sharedKernel = $"{SolutionAssemblies.RootNamespace}.SharedKernel";
        var violations = SolutionAssemblies.InLayer(Layer.ModuleContracts)
            .SelectMany(contracts => contracts.GetReferencedAssemblies()
                .Where(reference => !IsBcl(reference) && reference.Name != sharedKernel)
                .Select(reference => $"{SolutionAssemblies.NameOf(contracts)} references {reference.Name}"))
            .ToList();

        AssertNoViolations(violations, ".Contracts are the stable public API: BCL and SharedKernel only (rule 3).");
    }

    [TestMethod]
    public void BuildingBlocks_ReferenceModules_NeverHappens()
    {
        var violations = SolutionAssemblies.InLayer(Layer.BuildingBlock).Concat(SolutionAssemblies.InLayer(Layer.Platform))
            .SelectMany(block => ReferencedLayers(block)
                .Where(reference => reference.Layer is Layer.Module or Layer.ModuleContracts or Layer.ModuleCatalog)
                .Select(reference => $"{SolutionAssemblies.NameOf(block)} references {reference.Name}"))
            .ToList();

        AssertNoViolations(violations, "Building blocks and the platform never reference modules (rule 4).");
    }

    [TestMethod]
    public void DomainTypes_UseInfrastructureTypes_NeverHappens()
    {
        var rule = Types().That().ResideInNamespaceMatching(@".*\.Domain(\..*)?$")
            // NotDependOnAnyTypesThat filters the dependency targets themselves. NotDependOnAny(Types()...) would only
            // match types in the loaded architecture, and EF Core, ASP.NET Core and Azure SDK assemblies aren't loaded,
            // so that form passed vacuously (caught by eng/negative-checks.sh).
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^(Microsoft\.EntityFrameworkCore|Microsoft\.AspNetCore|Azure)(\..*)?$")
            .Because("the domain model stays free of infrastructure (rule 5)")
            .WithoutRequiringPositiveResults();

        AssertArchRule(rule);
    }

    [TestMethod]
    public void ModuleTypes_Public_OnlyTheModuleEntryPoint()
    {
        var modules = SolutionAssemblies.InLayer(Layer.Module).ToArray();
        if (modules.Length == 0)
        {
            return;
        }

        // EF Core generates migrations and the model snapshot as public types; `dotnet ef migrations add` must keep
        // working without hand edits, so they are the one exemption.
        var rule = Types().That().ResideInAssembly(modules[0], modules[1..]).And().ArePublic()
            .And().AreNotAssignableTo(typeof(Microsoft.EntityFrameworkCore.Migrations.Migration))
            .And().AreNotAssignableTo(typeof(Microsoft.EntityFrameworkCore.Infrastructure.ModelSnapshot))
            .Should().HaveNameEndingWith("Module")
            .Because("module internals are hidden; tests use InternalsVisibleTo (rule 6)");

        AssertArchRule(rule);
    }

    [TestMethod]
    public void Api_ServiceBusSdk_NotUsed()
    {
        var api = SolutionAssemblies.InLayer(Layer.Host).Single(a => SolutionAssemblies.NameOf(a) == $"{SolutionAssemblies.RootNamespace}.Api");
        var direct = api.GetReferencedAssemblies()
            .Where(reference => reference.Name!.StartsWith("Azure.Messaging.ServiceBus", StringComparison.Ordinal))
            .Select(reference => $"{SolutionAssemblies.NameOf(api)} references {reference.Name}")
            .ToList();
        AssertNoViolations(direct, "The API writes outbox rows; it never talks to Service Bus (rule 7).");

        var rule = Types().That().ResideInAssembly(api)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Azure\.Messaging\.ServiceBus(\..*)?$")
            .Because("the API writes outbox rows; it never talks to Service Bus (rule 7)");
        AssertArchRule(rule);
    }

    private static void AssertArchRule(IArchRule rule)
    {
        var failures = rule.Evaluate(SolutionAssemblies.Architecture)
            .Where(result => !result.Passed)
            .Select(result => result.Description)
            .ToList();

        AssertNoViolations(failures, rule.Description);
    }

    internal static void AssertNoViolations(IReadOnlyCollection<string> violations, string rule)
    {
        if (violations.Count > 0)
        {
            Assert.Fail($"{rule}{Environment.NewLine}{string.Join(Environment.NewLine, violations.Select(v => $"  - {v}"))}");
        }
    }

    private static IEnumerable<(string Name, Layer Layer)> ReferencedLayers(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(reference => (reference.Name!, Layer: SolutionAssemblies.LayerOf(reference)))
            .Where(reference => reference.Layer is not null)
            .Select(reference => (reference.Item1, reference.Layer!.Value));

    private static bool IsBcl(AssemblyName reference) =>
        reference.Name is "mscorlib" or "netstandard"
        || reference.Name!.StartsWith("System", StringComparison.Ordinal)
        || reference.Name.StartsWith("Microsoft.Win32", StringComparison.Ordinal);
}
