using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Rentals.Domain;

namespace Rentals.Api.Persistence;

/// <summary>
/// <c>rental_service_db</c>. Snake-case names match <c>datagen load</c> and TECH_LEAD.md §6.
/// The overlap exclusion constraint of ADR 0014 is added in the generated migration (raw SQL).
/// </summary>
public sealed class RentalDbContext(DbContextOptions<RentalDbContext> options) : DbContext(options)
{
    public DbSet<Rental> Rentals => Set<Rental>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("btree_gist");

        var rental = modelBuilder.Entity<Rental>();
        rental.ToTable("rental");
        rental.HasKey(r => r.Id);
        rental.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        rental.Property(r => r.VehicleId).HasColumnName("vehicle_id");
        rental.Property(r => r.DriverId).HasColumnName("driver_id");
        rental.Property(r => r.StartAt).HasColumnName("start_at").HasColumnType("timestamp with time zone");
        rental.Property(r => r.EndAt).HasColumnName("end_at").HasColumnType("timestamp with time zone");
        rental.HasIndex(r => new { r.VehicleId, r.StartAt, r.EndAt });
    }
}

/// <summary>Design-time factory for <c>dotnet ef</c> only (generating migrations does not connect).</summary>
public sealed class RentalDbContextDesignTimeFactory : IDesignTimeDbContextFactory<RentalDbContext>
{
    public RentalDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RentalDbContext>().UseNpgsql("Host=design-time-only").Options);
}
