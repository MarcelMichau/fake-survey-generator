using Microsoft.EntityFrameworkCore;

namespace FakeSurveyGenerator.Modularity.Persistence;

public sealed class AuditEntry
{
    public Guid Id { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Business verb, e.g. <c>orders.order.cancelled</c>; else <c>&lt;schema&gt;.&lt;entity&gt;.created|modified|deleted</c>.</summary>
    public required string Action { get; init; }

    public required string EntityType { get; init; }

    public required string EntityId { get; init; }

    public required string ActorId { get; init; }

    public required string ActorType { get; init; }

    public string? ClientAppId { get; init; }

    public string? OnBehalfOfId { get; init; }

    public required string Changes { get; init; }

    public string? Reason { get; init; }

    public string? TraceId { get; init; }
}

public static class AuditModel
{
    public static ModelBuilder AddAuditEntries(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<AuditEntry>(audit =>
        {
            audit.ToTable("AuditEntries");
            audit.HasKey(a => a.Id);
            audit.Property(a => a.Id).ValueGeneratedNever();
            audit.Property(a => a.Action).HasMaxLength(200);
            audit.Property(a => a.EntityType).HasMaxLength(200);
            audit.Property(a => a.EntityId).HasMaxLength(200);
            audit.Property(a => a.ActorId).HasMaxLength(200);
            audit.Property(a => a.ActorType).HasMaxLength(20);
            audit.Property(a => a.ClientAppId).HasMaxLength(200);
            audit.Property(a => a.OnBehalfOfId).HasMaxLength(200);
            audit.Property(a => a.Reason).HasMaxLength(1000);
            audit.Property(a => a.TraceId).HasMaxLength(32);
            audit.HasIndex(a => a.OccurredAt);
            audit.HasIndex(a => new { a.EntityType, a.EntityId });
        });

        return modelBuilder;
    }
}
