using System.Text.Json.Nodes;

namespace FakeSurveyGenerator.ContractTests;

[TestClass]
public sealed class CompatibilityCheckTests
{
    private const string Baseline = """
        { "type": "object", "properties": { "id": { "type": "string", "format": "uuid" }, "total": { "type": "number" },
          "lines": { "type": "array", "items": { "type": "object", "properties": { "sku": { "type": "string" } } } } },
          "required": [ "id" ] }
        """;

    [TestMethod]
    public void BreakingChanges_OptionalPropertyAdded_None() =>
        Assert.IsEmpty(Changes(Baseline.Replace("\"total\": { \"type\": \"number\" }", "\"total\": { \"type\": \"number\" }, \"note\": { \"type\": \"string\" }", StringComparison.Ordinal)));

    [TestMethod]
    public void BreakingChanges_PropertyRemoved_Reported() =>
        AssertSingle("$.total was removed", Changes(Baseline.Replace("\"total\": { \"type\": \"number\" },", "", StringComparison.Ordinal)));

    [TestMethod]
    public void BreakingChanges_TypeChanged_Reported() =>
        AssertSingle("$.total type changed from \"number\" to \"string\"", Changes(Baseline.Replace("\"total\": { \"type\": \"number\" }", "\"total\": { \"type\": \"string\" }", StringComparison.Ordinal)));

    [TestMethod]
    public void BreakingChanges_PropertyNewlyRequired_Reported() =>
        AssertSingle("$.total is newly required", Changes(Baseline.Replace("[ \"id\" ]", "[ \"id\", \"total\" ]", StringComparison.Ordinal)));

    [TestMethod]
    public void BreakingChanges_NestedArrayItemPropertyRemoved_Reported() =>
        AssertSingle("$.lines[].sku was removed", Changes(Baseline.Replace("\"sku\": { \"type\": \"string\" }", "", StringComparison.Ordinal)));

    private static void AssertSingle(string expected, string[] changes)
    {
        Assert.HasCount(1, changes, string.Join("; ", changes));
        Assert.AreEqual(expected, changes[0]);
    }

    private static string[] Changes(string current) =>
        [.. IntegrationEventSchemaTests.BreakingChanges(JsonNode.Parse(Baseline), JsonNode.Parse(current))];
}
