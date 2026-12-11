using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using FakeSurveyGenerator.Messaging;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class MessagingOptionsTests
{
    [TestMethod]
    public void RedeliveryIntervals_Unset_UsesOneFiveAndFifteenMinutes()
    {
        var options = Bind([]);

        Assert.IsNull(options.RedeliveryIntervals);
        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15) },
            MessagingOptions.DefaultRedeliveryIntervals.ToArray());
    }

    [TestMethod]
    public void RedeliveryIntervals_Configured_ReplacesTheDefaults()
    {
        var options = Bind(new() { ["Messaging:RedeliveryIntervals:0"] = "00:00:02", ["Messaging:RedeliveryIntervals:1"] = "00:00:04" });

        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4) }, options.RedeliveryIntervals);
    }

    [TestMethod]
    [DataRow("00:00:00.500")]
    [DataRow("1.00:00:01")]
    public void RedeliveryIntervals_EntryOutOfRange_FailsValidation(string interval)
    {
        var exception = Assert.ThrowsExactly<OptionsValidationException>(() => Bind(new() { ["Messaging:RedeliveryIntervals:0"] = interval }));

        StringAssert.Contains(exception.Message, "from 1 second to 1 day");
    }

    [TestMethod]
    public void RedeliveryIntervals_MoreThanTen_FailsValidation()
    {
        var settings = Enumerable.Range(0, 11).ToDictionary(i => $"Messaging:RedeliveryIntervals:{i}", _ => (string?)"00:01:00");

        var exception = Assert.ThrowsExactly<OptionsValidationException>(() => Bind(settings));

        StringAssert.Contains(exception.Message, "1 to 10 entries");
    }

    [TestMethod]
    public void AttributeRules_StillApply()
    {
        Assert.ThrowsExactly<OptionsValidationException>(() => Bind(new() { ["Messaging:MaxConcurrency"] = "0" }));
    }

    private static MessagingOptions Bind(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddIntegrationEventDispatch(new IntegrationEventRegistry([]));
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<MessagingOptions>>().Value;
    }
}
