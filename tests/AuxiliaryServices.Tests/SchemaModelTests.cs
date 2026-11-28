using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rentals.Api.Persistence;
using Users.Api.Persistence;
using Vehicles.Api.Persistence;

namespace AuxiliaryServices.Tests;

/// <summary>
/// EF Core models of the three auxiliary databases (no database needed). Table and column names
/// must match what <c>datagen load</c> copies into (DEV_REPORT §3.7) and TECH_LEAD.md §6.
/// </summary>
public sealed class SchemaModelTests
{
    [Fact]
    public void Vehicle_maps_to_vehicle_with_unique_plate()
    {
        var entity = Model<VehicleDbContext>(o => new VehicleDbContext(o)).FindEntityType(typeof(Vehicles.Domain.Vehicle))!;

        AssertTable(entity, "vehicle", ["id", "plate"]);
        var plateIndex = Assert.Single(entity.GetIndexes(), i => i.Properties.Select(p => p.GetColumnName()).SequenceEqual(["plate"]));
        Assert.True(plateIndex.IsUnique);
        Assert.Equal(7, entity.FindProperty(nameof(Vehicles.Domain.Vehicle.Plate))!.GetMaxLength());
    }

    [Fact]
    public void Driver_maps_to_driver()
    {
        var entity = Model<UserDbContext>(o => new UserDbContext(o)).FindEntityType(typeof(Users.Domain.Driver))!;

        AssertTable(entity, "driver", ["id", "name"]);
    }

    [Fact]
    public void Rental_maps_to_rental_with_the_active_rental_index()
    {
        var entity = Model<RentalDbContext>(o => new RentalDbContext(o)).FindEntityType(typeof(Rentals.Domain.Rental))!;

        AssertTable(entity, "rental", ["id", "vehicle_id", "driver_id", "start_at", "end_at"]);
        Assert.Contains(entity.GetIndexes(), i => i.Properties.Select(p => p.GetColumnName()).SequenceEqual(["vehicle_id", "start_at", "end_at"]));
        Assert.True(entity.FindProperty(nameof(Rentals.Domain.Rental.EndAt))!.IsNullable);
        Assert.Equal("timestamp with time zone", entity.FindProperty(nameof(Rentals.Domain.Rental.StartAt))!.GetColumnType());
    }

    [Fact]
    public void Rental_model_declares_the_btree_gist_extension()
    {
        var model = Model<RentalDbContext>(o => new RentalDbContext(o));

        Assert.Contains(model.GetAnnotations(), a => a.Name.Contains("btree_gist", StringComparison.Ordinal));
    }

    [Fact]
    public void Ids_are_never_generated_by_the_database()
    {
        // Ids come from the reference data (datagen), so the services never generate them.
        foreach (var entity in new[]
        {
            Model<VehicleDbContext>(o => new VehicleDbContext(o)).FindEntityType(typeof(Vehicles.Domain.Vehicle))!,
            Model<UserDbContext>(o => new UserDbContext(o)).FindEntityType(typeof(Users.Domain.Driver))!,
            Model<RentalDbContext>(o => new RentalDbContext(o)).FindEntityType(typeof(Rentals.Domain.Rental))!,
        })
        {
            Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, entity.FindPrimaryKey()!.Properties[0].ValueGenerated);
        }
    }

    private static IModel Model<TContext>(Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().UseNpgsql("Host=unused").Options;
        using var context = create(options);
        return context.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
    }

    private static void AssertTable(IEntityType entity, string table, string[] columns)
    {
        Assert.Equal(table, entity.GetTableName());
        Assert.Equal(columns.Order(StringComparer.Ordinal), entity.GetProperties().Select(p => p.GetColumnName()).Order(StringComparer.Ordinal));
    }
}
