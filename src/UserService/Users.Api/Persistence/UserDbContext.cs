using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Users.Domain;

namespace Users.Api.Persistence;

/// <summary><c>user_service_db</c>. Snake-case names match <c>datagen load</c> and TECH_LEAD.md §6.</summary>
public sealed class UserDbContext(DbContextOptions<UserDbContext> options) : DbContext(options)
{
    public DbSet<Driver> Drivers => Set<Driver>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var driver = modelBuilder.Entity<Driver>();
        driver.ToTable("driver");
        driver.HasKey(d => d.Id);
        driver.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        driver.Property(d => d.Name).HasColumnName("name").IsRequired();
    }
}

/// <summary>Design-time factory for <c>dotnet ef</c> only (generating migrations does not connect).</summary>
public sealed class UserDbContextDesignTimeFactory : IDesignTimeDbContextFactory<UserDbContext>
{
    public UserDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<UserDbContext>().UseNpgsql("Host=design-time-only").Options);
}
