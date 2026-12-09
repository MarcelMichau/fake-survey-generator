using System.Reflection;
using System.Xml.Linq;
using Architecture = ArchUnitNET.Domain.Architecture;
using ArchUnitNET.Loader;

namespace FakeSurveyGenerator.ArchitectureTests;

internal enum Layer { Host, ServiceDefaults, BuildingBlock, Platform, Module, ModuleContracts, ModuleCatalog }

internal static class SolutionAssemblies
{
    public const string RootNamespace = "FakeSurveyGenerator";

    private static readonly Lazy<IReadOnlyDictionary<Assembly, Layer>> s_layers = new(LoadLayers);
    private static readonly Lazy<Architecture> s_architecture = new(() =>
        new ArchLoader().LoadAssemblies([.. s_layers.Value.Keys]).Build());

    public static IReadOnlyDictionary<Assembly, Layer> Layers => s_layers.Value;

    public static Architecture Architecture => s_architecture.Value;

    public static IEnumerable<Assembly> InLayer(Layer layer) =>
        Layers.Where(pair => pair.Value == layer).Select(pair => pair.Key).OrderBy(a => a.GetName().Name, StringComparer.Ordinal);

    public static Layer? LayerOf(AssemblyName name) =>
        Layers.FirstOrDefault(pair => AssemblyName.ReferenceMatchesDefinition(pair.Key.GetName(), name)).Key is { } match
            ? Layers[match]
            : null;

    public static string NameOf(Assembly assembly) => assembly.GetName().Name!;

    public static DirectoryInfo RepositoryRoot { get; } = FindRepositoryRoot();

    public static string CatalogProjectName { get; } = $"{RootNamespace}.Modules";

    public static Modularity.IModule? ModuleIn(Assembly moduleAssembly) =>
        Modules.ModuleCatalog.All.FirstOrDefault(module => module.GetType().Assembly == moduleAssembly);

    public static IReadOnlyList<string> ModuleProjectsInSolution() =>
        [.. XDocument.Load(RepositoryRoot.EnumerateFiles("*.slnx").Single().FullName).Descendants("Project")
            .Select(project => project.Attribute("Path")?.Value.Replace('\\', '/'))
            .OfType<string>()
            .Where(IsModuleProject)];

    public static IReadOnlyList<string> ModuleProjectReferences(FileInfo project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return [.. XDocument.Load(project.FullName).Descendants("ProjectReference")
            .Select(reference => reference.Attribute("Include")?.Value)
            .OfType<string>()
            .Select(include => Path.GetRelativePath(RepositoryRoot.FullName,
                Path.GetFullPath(Path.Combine(project.DirectoryName!, include.Replace('\\', Path.DirectorySeparatorChar)))).Replace('\\', '/'))
            .Where(IsModuleProject)];
    }

    private static bool IsModuleProject(string path) =>
        path.StartsWith("src/Modules/", StringComparison.OrdinalIgnoreCase)
        && !Path.GetFileNameWithoutExtension(path).EndsWith(".Contracts", StringComparison.Ordinal)
        && Path.GetFileNameWithoutExtension(path) != CatalogProjectName;

    private static Dictionary<Assembly, Layer> LoadLayers()
    {
        var layers = new Dictionary<Assembly, Layer>();
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, $"{RootNamespace}.*.dll"))
        {
            var assembly = Assembly.LoadFrom(file);
            var layer = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "FakeSurveyGenerator.Layer")?.Value;
            if (layer is not null && Enum.TryParse<Layer>(layer, out var parsed))
            {
                layers[assembly] = parsed;
            }
        }

        return layers;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (directory.EnumerateFiles("*.slnx").Any())
            {
                return directory;
            }
        }

        throw new InvalidOperationException($"No .slnx found above {AppContext.BaseDirectory}.");
    }
}
