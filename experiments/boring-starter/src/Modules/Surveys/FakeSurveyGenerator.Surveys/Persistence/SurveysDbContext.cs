using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Persistence;

namespace FakeSurveyGenerator.Surveys.Persistence;

internal sealed class SurveysDbContext(DbContextOptions<SurveysDbContext> options) : DbContext(options)
{
    public const string Schema = "surveys";

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.AddModuleConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox().AddInbox().AddAuditEntries();
        modelBuilder.MapAggregateRowVersions();
    }
}

internal sealed class SurveysDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SurveysDbContext>
{
    public SurveysDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SurveysDbContext>()
            .UseSqlServer("Server=design-time-only", sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", SurveysDbContext.Schema))
            .Options);
}
