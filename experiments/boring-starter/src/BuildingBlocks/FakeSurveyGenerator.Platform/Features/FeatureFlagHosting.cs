using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration.AzureAppConfiguration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.FeatureManagement;
using Microsoft.FeatureManagement.FeatureFilters;
using Microsoft.Identity.Web;

namespace FakeSurveyGenerator.Platform.Features;

public static class FeatureFlagHosting
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    public static IHostApplicationBuilder AddFeatureFlags(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddFeatureManagement();
        if (builder.Services.Any(service => service.ServiceType == typeof(IConfigurationRefresherProvider)))
        {
            builder.Services.AddHostedService<AppConfigurationRefresher>();
        }

        return builder;
    }

    internal static void AddApiFeatureFlags(this IHostApplicationBuilder builder) =>
        builder.Services.AddFeatureManagement().WithTargeting<EntraTargetingContextAccessor>();

    public static IApplicationBuilder UseAppConfigurationRefresh(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.ApplicationServices.GetService<IConfigurationRefresherProvider>() is null ? app : app.UseAzureAppConfiguration();
    }
}

internal sealed class EntraTargetingContextAccessor(IHttpContextAccessor httpContextAccessor) : ITargetingContextAccessor
{
    public ValueTask<TargetingContext> GetContextAsync()
    {
        var user = httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal();
        var groups = user.FindAll("groups")
            .Concat(user.FindAll(ClaimConstants.Roles))
            .Concat(user.FindAll(ClaimConstants.Role))
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return ValueTask.FromResult(new TargetingContext { UserId = user.GetObjectId(), Groups = groups });
    }
}

internal sealed partial class AppConfigurationRefresher(IConfigurationRefresherProvider refreshers, TimeProvider clock, ILogger<AppConfigurationRefresher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(FeatureFlagHosting.RefreshInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            foreach (var refresher in refreshers.Refreshers)
            {
                if (!await refresher.TryRefreshAsync(stoppingToken))
                {
                    LogRefreshFailed(logger, refresher.AppConfigurationEndpoint);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refreshing flags and runtime settings from {Endpoint} failed; keeping the last values.")]
    private static partial void LogRefreshFailed(ILogger logger, Uri? endpoint);
}
