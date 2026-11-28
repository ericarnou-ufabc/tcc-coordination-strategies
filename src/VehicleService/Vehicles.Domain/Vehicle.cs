namespace Vehicles.Domain;

/// <summary>Fleet vehicle (Vehicle Service). Reference data loaded by <c>datagen load --target vehicle</c>.</summary>
public sealed class Vehicle(Guid id, string plate)
{
    public Guid Id { get; private set; } = id;

    /// <summary>Normalized plate (7 characters, uppercase, no separators), unique in the fleet.</summary>
    public string Plate { get; private set; } = plate;
}
