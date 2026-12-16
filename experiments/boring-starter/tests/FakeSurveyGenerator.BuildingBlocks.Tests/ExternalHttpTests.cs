using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Polly.Timeout;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.SharedKernel;

namespace FakeSurveyGenerator.BuildingBlocks.Tests;

[TestClass]
public sealed class ExternalHttpTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void ExternalSecrets_RequiresExplicitOptInAndVaultReferenceOutsideDevelopment()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration["ConnectionStrings:kv"] = "unused";
        builder.Configuration["ExternalSecrets:Enabled"] = "false";
        builder.AddExternalSecrets(development: false);
        builder.Configuration["ConnectionStrings:kv"] = null;
        builder.Configuration["ExternalSecrets:Enabled"] = "true";
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => builder.AddExternalSecrets(development: false));
        StringAssert.Contains(error.Message, "Key Vault");
    }

    [TestMethod]
    [DataRow(0, null)]
    [DataRow(-1, null)]
    [DataRow(1100, "2")]
    public void Unavailable_OnlyPositiveDelaysSetRetryAfter(int milliseconds, string? header)
    {
        var response = new DefaultHttpContext().Response;
        var result = new UnavailableError("rates.offline", "Try again.", TimeSpan.FromMilliseconds(milliseconds)).ToProblem(response);
        Assert.AreEqual(503, result.StatusCode);
        Assert.AreEqual("rates.offline", result.ProblemDetails.Extensions["code"]);
        Assert.AreEqual("Try again.", result.ProblemDetails.Detail);
        Assert.AreEqual(header, response.Headers.RetryAfter.FirstOrDefault());
    }

    [TestMethod]
    public async Task StandardBudget_ChangesOnlyTheSelectedClient()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.AddServiceDefaults();
        builder.Logging.AddFakeLogging();
        var fast = new TransientFailures();
        var normal = new TransientFailures();
        builder.Services.AddHttpClient("fast").ConfigurePrimaryHttpMessageHandler(() => fast)
            .ConfigureStandardBudget(options =>
            {
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(5);
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
                options.Retry.MaxRetryAttempts = 1;
                options.Retry.Delay = TimeSpan.Zero;
            });
        builder.Services.AddHttpClient("normal").ConfigurePrimaryHttpMessageHandler(() => normal);
        using var host = builder.Build();
        var clients = host.Services.GetRequiredService<IHttpClientFactory>();
        var url = new Uri("https://example.invalid/rates?location=synthetic-address");
        using var shortClient = clients.CreateClient("fast");
        using var defaultClient = clients.CreateClient("normal");
        using var first = await shortClient.GetAsync(url, TestContext.CancellationToken);
        using var second = await defaultClient.GetAsync(url, TestContext.CancellationToken);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, first.StatusCode);
        Assert.AreEqual(2, fast.Count);
        Assert.AreEqual(HttpStatusCode.OK, second.StatusCode);
        Assert.AreEqual(3, normal.Count);
        foreach (var log in host.Services.GetRequiredService<FakeLogCollector>().GetSnapshot())
        {
            Assert.DoesNotContain("synthetic-address", log.Message);
        }
    }

    [TestMethod]
    [DataRow(1, 2, HttpStatusCode.ServiceUnavailable)]
    [DataRow(2, 3, HttpStatusCode.OK)]
    public async Task StandardBudget_UsesValidatedModuleSettings(int retries, int attempts, HttpStatusCode expected)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.AddServiceDefaults();
        builder.Services.AddOptions<Budget>().Configure(b => b.Retries = retries).Validate(b => b.Retries is 1 or 2);
        var provider = new TransientFailures();
        builder.Services.AddHttpClient("rates").ConfigurePrimaryHttpMessageHandler(() => provider)
            .ConfigureStandardBudget((services, options) =>
            {
                options.Retry.MaxRetryAttempts = services.GetRequiredService<IOptions<Budget>>().Value.Retries;
                options.Retry.Delay = TimeSpan.Zero;
            });

        using var host = builder.Build();
        using var client = host.Services.GetRequiredService<IHttpClientFactory>().CreateClient("rates");
        using var response = await client.GetAsync(new Uri("https://example.invalid/rates"), TestContext.CancellationToken);
        Assert.AreEqual(expected, response.StatusCode);
        Assert.AreEqual(attempts, provider.Count);
    }

    [TestMethod]
    public async Task StandardBudget_InvalidModuleSettings_FailPipelineStartup()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.AddServiceDefaults();
        builder.Services.AddOptions<Budget>().Configure(b => b.Retries = 3)
            .Validate(b => b.Retries is 1 or 2, "Retries must be 1 or 2.");
        builder.Services.AddHttpClient("rates").ConfigureStandardBudget((services, options) =>
            options.Retry.MaxRetryAttempts = services.GetRequiredService<IOptions<Budget>>().Value.Retries);

        using var host = builder.Build();
        var error = await Assert.ThrowsExactlyAsync<OptionsValidationException>(() => host.StartAsync(TestContext.CancellationToken));
        Assert.AreEqual(typeof(Budget), error.OptionsType);
        Assert.AreEqual("Retries must be 1 or 2.", error.Failures.Single());
    }

    [TestMethod]
    public async Task StandardBudget_InvalidTimeoutCombination_FailsStartupValidation()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.AddServiceDefaults();
        builder.Services.AddHttpClient("invalid").ConfigureStandardBudget(options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(2);
        });
        using var host = builder.Build();
        var validator = host.Services.GetRequiredService<IAsyncStartupValidator>();
        await Assert.ThrowsExactlyAsync<OptionsValidationException>(async () =>
            await validator.ValidateAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task StandardBudget_SlowProvider_TimesOutAndPreservesCallerCancellation()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.AddServiceDefaults();
        builder.Services.AddHttpClient("slow").ConfigurePrimaryHttpMessageHandler(() => new SlowProvider())
            .ConfigureStandardBudget(options =>
            {
                options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(150);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromMilliseconds(500);
                options.Retry.MaxRetryAttempts = 1;
                options.Retry.Delay = TimeSpan.Zero;
            });
        using var host = builder.Build();
        using var client = host.Services.GetRequiredService<IHttpClientFactory>().CreateClient("slow");
        var url = new Uri("https://example.invalid/rates");
        await Assert.ThrowsExactlyAsync<TimeoutRejectedException>(() => client.GetAsync(url, TestContext.CancellationToken));
        await Assert.ThrowsAsync<OperationCanceledException>(() => client.GetAsync(url, new CancellationToken(canceled: true)));
    }

    private sealed class Budget
    {
        public int Retries { get; set; }
    }

    private sealed class SlowProvider : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Expected cancellation");
        }
    }

    private sealed class TransientFailures : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(++Count <= 2 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMilliseconds(10));
            return Task.FromResult(response);
        }
    }
}
