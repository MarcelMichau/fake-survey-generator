using Azure.Identity;
using FakeSurveyGenerator.Modularity;
using FakeSurveyGenerator.Surveys.Features.AnalyzeSurvey;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace FakeSurveyGenerator.Surveys.Infrastructure.SurveyAnalysis;

internal static class SurveyAnalysisConfiguration
{
    extension(IHostApplicationBuilder builder)
    {
        public IHostApplicationBuilder AddSurveyAnalysisConfiguration()
        {
            builder.Services.AddOptionsWithValidateOnStart<SurveyAnalysisOptions, SurveyAnalysisOptionsValidator>()
                .BindConfiguration(SurveyAnalysisOptions.SectionName)
                .Validate(options => options.Resilience.AttemptTimeout < options.Resilience.TotalRequestTimeout,
                    "The survey analysis attempt timeout must be shorter than the total request timeout.");

            builder.Services.AddSingleton<ISurveyAnalysisTokenProvider>(serviceProvider =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<SurveyAnalysisOptions>>().Value;
                var credentialOptions = new DefaultAzureCredentialOptions();
                if (!string.IsNullOrWhiteSpace(options.TenantId))
                {
                    credentialOptions.TenantId = options.TenantId;
                }

                return new AzureCredentialSurveyAnalysisTokenProvider(
                    new DefaultAzureCredential(credentialOptions),
                    serviceProvider.GetService<TimeProvider>() ?? TimeProvider.System);
            });

            builder.Services
                .AddHttpClient<ISurveySemanticAnalyzer, DecisionSurveySemanticAnalyzer>((serviceProvider, client) =>
                {
                    var options = serviceProvider.GetRequiredService<IOptions<SurveyAnalysisOptions>>().Value;
                    if (!string.IsNullOrWhiteSpace(options.Endpoint))
                    {
                        client.BaseAddress = new Uri($"{options.Endpoint.TrimEnd('/')}/providers/microsoft/");
                    }

                    client.Timeout = Timeout.InfiniteTimeSpan;
                })
                .ConfigureStandardBudget((serviceProvider, options) =>
                {
                    var resilience = serviceProvider.GetRequiredService<IOptions<SurveyAnalysisOptions>>().Value.Resilience;
                    options.AttemptTimeout.Timeout = resilience.AttemptTimeout;
                    options.TotalRequestTimeout.Timeout = resilience.TotalRequestTimeout;
                    options.CircuitBreaker.SamplingDuration = resilience.CircuitBreakerSamplingDuration;
                    options.CircuitBreaker.MinimumThroughput = resilience.CircuitBreakerMinimumThroughput;
                    options.CircuitBreaker.FailureRatio = resilience.CircuitBreakerFailureRatio;
                    options.RateLimiter.DefaultRateLimiterOptions.PermitLimit = resilience.ConcurrencyLimit;
                    options.RateLimiter.DefaultRateLimiterOptions.QueueLimit = 0;
                    options.Retry.DisableForUnsafeHttpMethods();
                })
                .AddHttpMessageHandler(() => new SurveyAnalysisResponseBufferingHandler());

            return builder;
        }
    }
}
