using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Platform.Idempotency;

namespace FakeSurveyGenerator.Platform.Persistence;

public static class PlatformDatabase
{
    public static IHostApplicationBuilder AddPlatformDatabase(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddDbContext<PlatformDbContext>(options => options.UseSqlServer(
            builder.Configuration.GetConnectionString(ModuleDatabase.ConnectionName),
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", PlatformDbContext.Schema)));
        builder.EnrichSqlServerDbContext<PlatformDbContext>();
        return builder;
    }

    public static IHostApplicationBuilder AddPlatformMigrations(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.SectionName).ValidateOnStart();
        builder.Services.TryAddSingleton<Microsoft.Extensions.Options.IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
        return builder.AddPlatformDatabase().AddMigrations<PlatformDbContext>();
    }
}
