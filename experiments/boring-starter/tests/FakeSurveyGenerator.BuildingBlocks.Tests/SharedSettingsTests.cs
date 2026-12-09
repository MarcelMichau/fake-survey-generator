using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class SharedSettingsTests
{
    [TestMethod]
    public void For_BaseAndOverlay_OverlayWinsAndKeysAreFlattenedLikeConfiguration()
    {
        var appHost = Configuration("""
            {
              "SharedSettings": {
                "Orders": { "Limit": 5, "Recipients": [ "a@x", "b@x" ] },
                "Other": "base",
                "Environments": {
                  "Dev": { "Other": "dev", "Extra": { "On": true } },
                  "Prod": { "Other": "prod" }
                }
              },
              "Logging": { "LogLevel": { "Default": "Information" } }
            }
            """);

        var settings = SharedSettings.For(appHost, "Dev");

        CollectionAssert.AreEqual(
            new[]
            {
                Pair("Extra:On", "True"), Pair("Orders:Limit", "5"), Pair("Orders:Recipients:0", "a@x"),
                Pair("Orders:Recipients:1", "b@x"), Pair("Other", "dev"),
            },
            settings.ToArray());
    }

    [TestMethod]
    public void For_EnvironmentWithoutOverlay_BaseOnly()
    {
        var appHost = Configuration("""{ "SharedSettings": { "A": "1", "Environments": { "Prod": { "A": "2" } } } }""");

        CollectionAssert.AreEqual(new[] { Pair("A", "1") }, SharedSettings.For(appHost, "Testing").ToArray());
    }

    [TestMethod]
    public void For_EnvironmentName_MatchedLikeConfigurationKeys()
    {
        var appHost = Configuration("""{ "SharedSettings": { "Environments": { "Dev": { "A": "dev" } } } }""");

        CollectionAssert.AreEqual(new[] { Pair("A", "dev") }, SharedSettings.For(appHost, "dev").ToArray());
    }

    [TestMethod]
    public void For_NoSection_NoSettings() =>
        Assert.IsEmpty(SharedSettings.For(Configuration("""{ "Logging": {} }"""), "Dev"));

    [TestMethod]
    [DataRow("AzureMonitor:SamplingRatio", "AzureMonitor__SamplingRatio")]
    [DataRow("Orders:Recipients:0", "Orders__Recipients__0")]
    public void EnvironmentVariableName_ConfigurationKey_DoubleUnderscores(string key, string expected) =>
        Assert.AreEqual(expected, SharedSettings.EnvironmentVariableName(key));

    [TestMethod]
    public void EnvironmentVariables_ReadBackByAHost_SameKeyValues()
    {
        var settings = SharedSettings.For(
            Configuration("""{ "SharedSettings": { "Orders": { "Recipients": [ "a@x" ], "Limit": 5 } } }"""), "Dev");
        var prefix = $"STARTER_SHARED_{Guid.NewGuid():N}_";
        try
        {
            foreach (var (key, value) in settings)
            {
                Environment.SetEnvironmentVariable(prefix + SharedSettings.EnvironmentVariableName(key), value);
            }

            var host = new ConfigurationBuilder().AddEnvironmentVariables(prefix).Build();
            foreach (var (key, value) in settings)
            {
                Assert.AreEqual(value, host[key], key);
            }
        }
        finally
        {
            foreach (var (key, _) in settings)
            {
                Environment.SetEnvironmentVariable(prefix + SharedSettings.EnvironmentVariableName(key), null);
            }
        }
    }

    private static IConfiguration Configuration(string json) =>
        new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

    private static KeyValuePair<string, string> Pair(string key, string value) => KeyValuePair.Create(key, value);
}
