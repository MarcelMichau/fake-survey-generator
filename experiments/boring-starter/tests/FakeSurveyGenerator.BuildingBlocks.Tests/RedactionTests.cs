using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed partial class RedactionTests
{
    [TestMethod]
    public void LogProperties_PersonalDataProperty_IsErased()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.AddServiceDefaults();
        builder.Logging.AddFakeLogging();
        using var host = builder.Build();
        var logger = host.Services.GetRequiredService<ILogger<RedactionTests>>();

        var customer = new Customer("CUST-1", "1 Long Street, Cape Town");
        LogCustomer(logger, customer);

        var record = host.Services.GetRequiredService<FakeLogCollector>().LatestRecord;
        var state = record.StructuredState!.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        Assert.AreEqual("CUST-1", state["customer.Reference"]);
        Assert.AreEqual("", state["customer.DeliveryAddress"] ?? "");
        Assert.DoesNotContain("Long Street", record.Message);
    }

    internal sealed record Customer(string Reference, [property: PersonalData] string DeliveryAddress);

    [LoggerMessage(Level = LogLevel.Information, Message = "Customer updated.")]
    private static partial void LogCustomer(ILogger logger, [LogProperties] Customer customer);
}
