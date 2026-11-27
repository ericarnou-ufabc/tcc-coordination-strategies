namespace Fines.Application.Ports;

/// <summary>User Service over HTTP via ALB (ADR 0004), Step 3.</summary>
public interface IUserClient
{
    /// <returns>The driver with <paramref name="driverId"/>, or <c>null</c> (data inconsistency, R7).</returns>
    Task<DriverDto?> FindDriverAsync(Guid driverId, CancellationToken ct);
}

public sealed record DriverDto(Guid Id, string Name);
