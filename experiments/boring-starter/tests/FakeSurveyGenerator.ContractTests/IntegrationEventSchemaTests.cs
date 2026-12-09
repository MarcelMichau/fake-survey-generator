using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.ContractTests;

/// <summary>
/// Integration-event schemas (design-testing.md, layer 5). Each event in a module's <c>.Contracts</c> project gets a JSON
/// Schema from its module's source-generated JSON metadata (what goes on the wire), committed as
/// <c>contracts/&lt;subject&gt;.schema.json</c>. Any difference fails until the snapshot is updated, and a breaking change
/// to an existing version fails outright: a breaking change needs a new <c>V2</c> type. CI compares with the base
/// branch's snapshots (<c>CONTRACTS_BASELINE</c>), so an updated snapshot can't hide a breaking change.
/// </summary>
[TestClass]
public sealed class IntegrationEventSchemaTests
{
    private const string Folder = "contracts";

    [TestMethod]
    public void Schemas_MatchTheCommittedSnapshots()
    {
        foreach (var (subject, schema) in CurrentSchemas())
        {
            if (Snapshots.Updating)
            {
                var breaking = BreakingChanges(Snapshots.Read(Snapshots.PathOf(SnapshotPath(subject))), schema).ToList();
                Assert.IsEmpty(breaking, $"Not updating {subject}: {string.Join("; ", breaking)}. Add a new version of the event instead.");
            }

            Snapshots.AssertMatches(SnapshotPath(subject), schema, $"schema of {subject}");
        }
    }

    [TestMethod]
    public void Schemas_HaveNoBreakingChangesFromTheBaseline()
    {
        var baseline = Environment.GetEnvironmentVariable("CONTRACTS_BASELINE") is { Length: > 0 } folder
            ? new DirectoryInfo(folder)
            : new DirectoryInfo(Snapshots.PathOf(Folder));
        var current = CurrentSchemas();

        var failures = new List<string>();
        foreach (var file in baseline.Exists ? baseline.EnumerateFiles("*.schema.json") : [])
        {
            var subject = file.Name[..^".schema.json".Length];
            if (!current.TryGetValue(subject, out var schema))
            {
                continue;
            }

            failures.AddRange(BreakingChanges(JsonNode.Parse(File.ReadAllText(file.FullName)), schema).Select(change => $"{subject}: {change}"));
        }

        Assert.IsEmpty(failures, $"Breaking changes to published integration events (add a new version instead): {string.Join("; ", failures)}");
    }

    [TestMethod]
    public void Snapshots_EachHasAnEvent()
    {
        var folder = new DirectoryInfo(Snapshots.PathOf(Folder));
        var current = CurrentSchemas();
        foreach (var file in folder.Exists ? folder.EnumerateFiles("*.schema.json") : [])
        {
            var subject = file.Name[..^".schema.json".Length];
            if (current.ContainsKey(subject))
            {
                continue;
            }

            if (Snapshots.Updating)
            {
                file.Delete();
                continue;
            }

            Assert.Fail($"{Folder}/{file.Name} has no event with subject {subject}. Delete it once no consumer handles that version.");
        }
    }

    internal static IEnumerable<string> BreakingChanges(JsonNode? baseline, JsonNode? current, string path = "$")
    {
        if (baseline is not JsonObject before)
        {
            yield break;
        }

        if (current is not JsonObject after)
        {
            yield return $"{path} was removed";
            yield break;
        }

        foreach (var keyword in new[] { "type", "format", "enum" })
        {
            if (!JsonNode.DeepEquals(before[keyword], after[keyword]))
            {
                yield return $"{path} {keyword} changed from {before[keyword]?.ToJsonString() ?? "none"} to {after[keyword]?.ToJsonString() ?? "none"}";
            }
        }

        var required = (before["required"] as JsonArray ?? []).Select(name => name!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        foreach (var name in (after["required"] as JsonArray ?? []).Select(name => name!.GetValue<string>()).Where(name => !required.Contains(name)))
        {
            yield return $"{path}.{name} is newly required";
        }

        foreach (var (name, property) in before["properties"] as JsonObject ?? [])
        {
            foreach (var change in BreakingChanges(property, after["properties"]?[name], $"{path}.{name}"))
            {
                yield return change;
            }
        }

        foreach (var change in BreakingChanges(before["items"], after["items"], $"{path}[]"))
        {
            yield return change;
        }
    }

    private static string SnapshotPath(string subject) => $"{Folder}/{subject}.schema.json";

    private static Dictionary<string, JsonNode> CurrentSchemas()
    {
        var schemas = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var assembly in ContractAssemblies())
        {
            var contexts = assembly.GetTypes()
                .Where(type => type.IsSubclassOf(typeof(JsonSerializerContext)) && !type.IsAbstract)
                .Select(type => (JsonSerializerContext)type.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!)
                .ToList();

            foreach (var type in assembly.GetTypes().Where(type => type.IsAssignableTo(typeof(IIntegrationEvent)) && type is { IsInterface: false, IsAbstract: false }))
            {
                var subject = (string)type.GetProperty(nameof(IIntegrationEvent.Subject), BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
                var typeInfo = contexts.Select(context => context.GetTypeInfo(type)).FirstOrDefault(info => info is not null)
                    ?? throw new AssertFailedException($"{type.FullName} has no source-generated JSON metadata in {assembly.GetName().Name}.");
                schemas.Add(subject, typeInfo.GetJsonSchemaAsNode(new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true }));
            }
        }

        return schemas;
    }

    private static IEnumerable<Assembly> ContractAssemblies() =>
        Directory.EnumerateFiles(AppContext.BaseDirectory, "*.Contracts.dll")
            .Select(path => Assembly.Load(AssemblyName.GetAssemblyName(path)))
            .OrderBy(assembly => assembly.GetName().Name, StringComparer.Ordinal);
}
