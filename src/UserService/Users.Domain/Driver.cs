namespace Users.Domain;

/// <summary>Driver (User Service). Reference data loaded by <c>datagen load --target user</c>.</summary>
public sealed class Driver(Guid id, string name)
{
    public Guid Id { get; private set; } = id;

    public string Name { get; private set; } = name;
}
