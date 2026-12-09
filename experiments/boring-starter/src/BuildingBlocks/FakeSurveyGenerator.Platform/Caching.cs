using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace FakeSurveyGenerator.Platform;

public static class Caching
{
    public static IHostApplicationBuilder AddApplicationCache(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddHybridCache();
        return builder;
    }
}
