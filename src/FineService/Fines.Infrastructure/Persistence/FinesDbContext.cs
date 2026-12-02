using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Fines.Infrastructure.Persistence;

/// <summary><c>fine_service_db</c> (TECH_LEAD.md §6). Snake-case names; metric instants only from <c>clock_timestamp()</c>.</summary>
public sealed class FinesDbContext(DbContextOptions<FinesDbContext> options) : DbContext(options)
{
    public DbSet<FineRow> Fines => Set<FineRow>();

    public DbSet<InfractionTypeRow> InfractionTypes => Set<InfractionTypeRow>();

    public DbSet<ProcessingHistoryRow> ProcessingHistory => Set<ProcessingHistoryRow>();

    public DbSet<OrchestrationStateRow> OrchestrationState => Set<OrchestrationStateRow>();

    public DbSet<OutboxRow> Outbox => Set<OutboxRow>();

    public DbSet<InboxRow> Inbox => Set<InboxRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var fine = modelBuilder.Entity<FineRow>();
        fine.ToTable("fine");
        fine.HasKey(f => f.Id);
        fine.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        fine.Property(f => f.ReceivedAt).HasColumnName("received_at").HasDefaultValueSql("clock_timestamp()").ValueGeneratedOnAdd();
        fine.Property(f => f.RawPayload).HasColumnName("raw_payload").HasColumnType("jsonb");
        fine.Property(f => f.IssuingAuthority).HasColumnName("issuing_authority").HasMaxLength(10);
        fine.Property(f => f.NoticeNumber).HasColumnName("notice_number").HasMaxLength(20);
        fine.Property(f => f.LicensePlate).HasColumnName("license_plate").HasMaxLength(7);
        fine.Property(f => f.InfractionCode).HasColumnName("infraction_code").HasMaxLength(6);
        fine.Property(f => f.OccurredAt).HasColumnName("occurred_at");
        fine.Property(f => f.Location).HasColumnName("location").HasMaxLength(200);
        fine.Property(f => f.NotifiedAt).HasColumnName("notified_at");
        fine.Property(f => f.DeliveredAt).HasColumnName("delivered_at");
        fine.Property(f => f.VehicleId).HasColumnName("vehicle_id");
        fine.Property(f => f.RentalId).HasColumnName("rental_id");
        fine.Property(f => f.DriverId).HasColumnName("driver_id");
        fine.Property(f => f.Severity).HasColumnName("severity");
        fine.Property(f => f.Points).HasColumnName("points");
        fine.Property(f => f.Amount).HasColumnName("amount").HasColumnType("numeric(10,2)");
        fine.Property(f => f.CaptureOutcome).HasColumnName("capture_outcome");
        fine.Property(f => f.VehicleIdentificationOutcome).HasColumnName("vehicle_identification_outcome");
        fine.Property(f => f.DriverIdentificationOutcome).HasColumnName("driver_identification_outcome");
        fine.Property(f => f.ClassificationOutcome).HasColumnName("classification_outcome");
        fine.Property(f => f.DeadlineCheckOutcome).HasColumnName("deadline_check_outcome");
        fine.Property(f => f.RoutingDecision).HasColumnName("routing_decision");
        fine.Property(f => f.CompletedAt).HasColumnName("completed_at");
        // R4 lookup: same key, earlier (received_at, id).
        fine.HasIndex(f => new { f.IssuingAuthority, f.NoticeNumber, f.ReceivedAt, f.Id });

        var type = modelBuilder.Entity<InfractionTypeRow>();
        type.ToTable("infraction_type");
        type.HasKey(t => t.Code);
        type.Property(t => t.Code).HasColumnName("code").HasMaxLength(6);
        type.Property(t => t.Description).HasColumnName("description");
        type.Property(t => t.Severity).HasColumnName("severity");
        type.Property(t => t.Multiplier).HasColumnName("multiplier");

        var history = modelBuilder.Entity<ProcessingHistoryRow>();
        history.ToTable("processing_history");
        history.HasKey(h => new { h.FineId, h.Step }); // UNIQUE(fine_id, step): idempotency key in E1 (EQ4)
        history.Property(h => h.FineId).HasColumnName("fine_id");
        history.Property(h => h.Step).HasColumnName("step");
        history.Property(h => h.Outcome).HasColumnName("outcome");
        history.Property(h => h.StartedAt).HasColumnName("started_at");
        history.Property(h => h.FinishedAt).HasColumnName("finished_at");
        history.HasOne<FineRow>().WithMany().HasForeignKey(h => h.FineId);

        var state = modelBuilder.Entity<OrchestrationStateRow>();
        state.ToTable("orchestration_state");
        state.HasKey(s => s.FineId);
        state.Property(s => s.FineId).HasColumnName("fine_id");
        state.Property(s => s.LastStep).HasColumnName("last_step");
        state.Property(s => s.LastOutcome).HasColumnName("last_outcome");
        state.Property(s => s.NextStep).HasColumnName("next_step");
        state.HasOne<FineRow>().WithMany().HasForeignKey(s => s.FineId);

        var outbox = modelBuilder.Entity<OutboxRow>();
        outbox.ToTable("outbox");
        outbox.HasKey(o => o.Id);
        outbox.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        outbox.Property(o => o.FineId).HasColumnName("fine_id");
        outbox.Property(o => o.DetailType).HasColumnName("detail_type");
        outbox.Property(o => o.Payload).HasColumnName("payload").HasColumnType("jsonb");
        outbox.Property(o => o.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("clock_timestamp()").ValueGeneratedOnAdd();
        outbox.Property(o => o.PublishedAt).HasColumnName("published_at");
        outbox.HasIndex(o => o.FineId);
        outbox.HasIndex(o => o.CreatedAt).HasFilter("published_at IS NULL"); // the publisher's polling query

        var inbox = modelBuilder.Entity<InboxRow>();
        inbox.ToTable("inbox");
        inbox.HasKey(i => i.MessageId); // duplicate delivery = key conflict (EQ4)
        inbox.Property(i => i.MessageId).HasColumnName("message_id").ValueGeneratedNever();
        inbox.Property(i => i.FineId).HasColumnName("fine_id");
        inbox.Property(i => i.ReceivedAt).HasColumnName("received_at").HasDefaultValueSql("clock_timestamp()").ValueGeneratedOnAdd();
        inbox.HasIndex(i => i.FineId);
    }
}

/// <summary>Design-time factory for <c>dotnet ef</c> only (generating migrations does not connect).</summary>
public sealed class FinesDbContextDesignTimeFactory : IDesignTimeDbContextFactory<FinesDbContext>
{
    public FinesDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FinesDbContext>().UseNpgsql("Host=design-time-only").Options);
}
