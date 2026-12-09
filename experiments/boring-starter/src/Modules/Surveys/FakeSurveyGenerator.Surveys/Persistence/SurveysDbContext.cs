using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using FakeSurveyGenerator.Messaging;
using FakeSurveyGenerator.Modularity.Persistence;
using FakeSurveyGenerator.Surveys.Domain;
using FakeSurveyGenerator.Surveys.Persistence.Configurations;

namespace FakeSurveyGenerator.Surveys.Persistence;

internal sealed class SurveysDbContext(DbContextOptions<SurveysDbContext> options) : DbContext(options)
{
    public const string Schema = "surveys";

    public DbSet<User> Users => Set<User>();

    public DbSet<Survey> Surveys => Set<Survey>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.AddModuleConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new SurveyConfiguration());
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
