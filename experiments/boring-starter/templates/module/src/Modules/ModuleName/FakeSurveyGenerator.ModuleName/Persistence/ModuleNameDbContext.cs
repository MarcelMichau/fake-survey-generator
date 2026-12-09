using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Persistence;
#if (withExample)
using FakeSurveyGenerator.ModuleName.Domain;
using FakeSurveyGenerator.ModuleName.Persistence.Configurations;
#endif

namespace FakeSurveyGenerator.ModuleName.Persistence;

internal sealed class ModuleNameDbContext(DbContextOptions<ModuleNameDbContext> options) : DbContext(options)
{
    public const string Schema = "modulename";

#if (withExample)
    public DbSet<ModuleNameItem> Items => Set<ModuleNameItem>();

#endif
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.AddModuleConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
#if (withExample)
        modelBuilder.ApplyConfiguration(new ModuleNameItemConfiguration());
#endif
        modelBuilder.AddOutbox().AddInbox().AddAuditEntries();
        modelBuilder.MapAggregateRowVersions();
    }
}

internal sealed class ModuleNameDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ModuleNameDbContext>
{
    public ModuleNameDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ModuleNameDbContext>()
            .UseSqlServer("Server=design-time-only", sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ModuleNameDbContext.Schema))
            .Options);
}
