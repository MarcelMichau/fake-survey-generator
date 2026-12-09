using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using FakeSurveyGenerator.Modularity.Idempotency;

namespace FakeSurveyGenerator.Platform.Idempotency;

public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public const string Schema = "platform";

    internal DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<IdempotencyRecord>(record =>
        {
            record.ToTable("IdempotencyRecords");
            record.HasKey(r => new { r.CallerId, r.Key });
            record.Property(r => r.CallerId).HasMaxLength(200);
            record.Property(r => r.Key).HasMaxLength(IdempotencyEndpoints.MaxKeyLength);
            record.Property(r => r.RequestHash).HasMaxLength(64).IsFixedLength();
            record.Property(r => r.State).HasConversion<string>().HasMaxLength(20);
            record.Property(r => r.Version).IsRowVersion();
            record.HasIndex(r => r.ExpiresAt);
        });
    }
}

internal enum IdempotencyState
{
    InProgress,
    Completed,
}

internal sealed class IdempotencyRecord
{
    public required string CallerId { get; init; }

    public required string Key { get; init; }

    public required string RequestHash { get; set; }

    public IdempotencyState State { get; set; }

    public DateTimeOffset LeaseUntil { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public int? ResponseStatus { get; set; }

    public string? ResponseHeaders { get; set; }

    public byte[]? ResponseBody { get; set; }

    public byte[] Version { get; set; } = [];
}

internal sealed class PlatformDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PlatformDbContext>()
            .UseSqlServer("Server=design-time-only", sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", PlatformDbContext.Schema))
            .Options);
}
