using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Vehicles.Domain;

namespace Vehicles.Api.Persistence;

/// <summary><c>vehicle_service_db</c>. Snake-case names match <c>datagen load</c> and TECH_LEAD.md §6.</summary>
public sealed class VehicleDbContext(DbContextOptions<VehicleDbContext> options) : DbContext(options)
{
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var vehicle = modelBuilder.Entity<Vehicle>();
        vehicle.ToTable("vehicle");
        vehicle.HasKey(v => v.Id);
        vehicle.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
        vehicle.Property(v => v.Plate).HasColumnName("plate").HasMaxLength(7).IsRequired();
        vehicle.HasIndex(v => v.Plate).IsUnique();
    }
}

/// <summary>Design-time factory for <c>dotnet ef</c> only (generating migrations does not connect).</summary>
public sealed class VehicleDbContextDesignTimeFactory : IDesignTimeDbContextFactory<VehicleDbContext>
{
    public VehicleDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<VehicleDbContext>().UseNpgsql("Host=design-time-only").Options);
}
