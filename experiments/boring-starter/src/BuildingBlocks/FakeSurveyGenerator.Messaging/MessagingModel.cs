using Microsoft.EntityFrameworkCore;

namespace FakeSurveyGenerator.Messaging;

public static class MessagingModel
{
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.HasSequence<long>(OutboxMessage.SequenceName);
        modelBuilder.Entity<OutboxMessage>(outbox =>
        {
            outbox.ToTable("OutboxMessages");
            outbox.HasKey(m => m.SequenceNumber);
            outbox.Property(m => m.SequenceNumber).ValueGeneratedNever();
            outbox.Property(m => m.Id).ValueGeneratedNever();
            outbox.HasIndex(m => m.Id).IsUnique();
            outbox.Property(m => m.Type).HasMaxLength(OutboxMessage.MaxTypeLength);
            outbox.Property(m => m.OrderingKey).HasMaxLength(OutboxMessage.MaxOrderingKeyLength);
            outbox.Property(m => m.InitiatedBy).HasMaxLength(200);
            outbox.Property(m => m.TraceParent).HasMaxLength(100);
            outbox.Property(m => m.LastError).HasMaxLength(2000);
            outbox.HasIndex(m => m.SequenceNumber).HasFilter("[SentAt] IS NULL").HasDatabaseName("IX_OutboxMessages_Unsent");
        });

        return modelBuilder;
    }

    public static ModelBuilder AddInbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<InboxMessage>(inbox =>
        {
            inbox.ToTable("InboxMessages");
            inbox.HasKey(m => new { m.MessageId, m.Handler });
            inbox.Property(m => m.MessageId).HasMaxLength(100);
            inbox.Property(m => m.Handler).HasMaxLength(200);
        });

        return modelBuilder;
    }
}
