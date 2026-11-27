using Fines.Application.Ports;
using Fines.Application.Steps.Capture;
using Fines.Domain;

namespace Fines.Application.Tests.Steps;

/// <summary>In-memory fine store; models <c>fine</c> rows and the R4 earlier-duplicate lookup.</summary>
internal sealed class InMemoryFineRepository : IFineRepository, IFineIntakeReader
{
    public Dictionary<Guid, Fine> Fines { get; } = [];

    public Dictionary<Guid, FineIntake> Intakes { get; } = [];

    /// <summary>Fine ids for which an earlier fine with the same notice exists.</summary>
    public HashSet<Guid> HaveEarlierDuplicate { get; } = [];

    public List<(Guid FineId, InfractionNotice Notice)> DuplicateLookups { get; } = [];

    public List<Guid> Completed { get; } = [];

    public Task<Fine> GetAsync(Guid fineId, CancellationToken ct) =>
        Fines.TryGetValue(fineId, out var fine)
            ? Task.FromResult(fine)
            : throw new InvalidOperationException($"Fine {fineId} not found.");

    public Task<bool> ExistsEarlierWithSameNoticeAsync(Guid fineId, InfractionNotice notice, CancellationToken ct)
    {
        DuplicateLookups.Add((fineId, notice));
        return Task.FromResult(HaveEarlierDuplicate.Contains(fineId));
    }

    public Task MarkCompletedAsync(Guid fineId, CancellationToken ct)
    {
        Completed.Add(fineId);
        return Task.CompletedTask;
    }

    public void Register(Fine fine) => Fines.Add(fine.Id, fine);

    Task<FineIntake> IFineIntakeReader.GetAsync(Guid fineId, CancellationToken ct) =>
        Intakes.TryGetValue(fineId, out var intake)
            ? Task.FromResult(intake)
            : throw new InvalidOperationException($"Intake of fine {fineId} not found.");
}

internal sealed class InMemoryInfractionTypes : IInfractionTypeRepository
{
    public Dictionary<string, InfractionType> Types { get; } = new(StringComparer.Ordinal);

    public Task<InfractionType?> FindAsync(string code, CancellationToken ct) =>
        Task.FromResult(Types.GetValueOrDefault(code));
}

internal sealed class CountingUnitOfWork : IUnitOfWork
{
    public int Commits { get; private set; }

    public Task CommitAsync(CancellationToken ct)
    {
        Commits++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeVehicleClient : IVehicleClient
{
    public Dictionary<LicensePlate, VehicleDto> Fleet { get; } = [];

    public Task<VehicleDto?> FindByPlateAsync(LicensePlate plate, CancellationToken ct) =>
        Task.FromResult(Fleet.GetValueOrDefault(plate));
}

internal sealed class FakeRentalClient : IRentalClient
{
    public RentalDto? ActiveRental { get; set; }

    public List<(Guid VehicleId, DateTimeOffset At)> Queries { get; } = [];

    public Task<RentalDto?> GetActiveRentalAsync(Guid vehicleId, DateTimeOffset at, CancellationToken ct)
    {
        Queries.Add((vehicleId, at));
        return Task.FromResult(ActiveRental);
    }
}

internal sealed class FakeUserClient : IUserClient
{
    public Dictionary<Guid, DriverDto> Drivers { get; } = [];

    public List<Guid> Queries { get; } = [];

    public Task<DriverDto?> FindDriverAsync(Guid driverId, CancellationToken ct)
    {
        Queries.Add(driverId);
        return Task.FromResult(Drivers.GetValueOrDefault(driverId));
    }
}
