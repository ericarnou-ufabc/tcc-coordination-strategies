using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Application.Steps;
using Fines.Application.Steps.Capture;
using Fines.Application.Steps.Classification;
using Fines.Application.Steps.DeadlineCheck;
using Fines.Application.Steps.DriverIdentification;
using Fines.Application.Steps.Routing;
using Fines.Application.Steps.VehicleIdentification;
using Fines.Domain;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static Fines.Application.Tests.Steps.StepTestData;

namespace Fines.Application.Tests.Steps;

public sealed class PipelineStepsRegistrationTests
{
    private readonly InMemoryFineRepository _fines = new();
    private readonly InMemoryInfractionTypes _types = new();
    private readonly CountingUnitOfWork _uow = new();
    private readonly FakeVehicleClient _vehicles = new();
    private readonly FakeRentalClient _rentals = new();
    private readonly FakeUserClient _users = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_six_steps_run_through_the_dispatcher_on_the_happy_path()
    {
        _types.Types.Add(InfractionCode, MatchingType());
        _vehicles.Fleet.Add(LicensePlate.Parse("ABC1D23"), new VehicleDto(VehicleId, "ABC1D23"));
        _rentals.ActiveRental = new RentalDto(RentalId, VehicleId, DriverId, OccurredAt.AddDays(-1), null);
        _users.Drivers.Add(DriverId, new DriverDto(DriverId, "Maria"));
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<ICommandDispatcher>();

        StepResult[] results =
        [
            await dispatcher.SendAsync(new CaptureCommand(FineId, ValidIntake()), Ct),
            await dispatcher.SendAsync(new VehicleIdentificationCommand(FineId), Ct),
            await dispatcher.SendAsync(new DriverIdentificationCommand(FineId), Ct),
            await dispatcher.SendAsync(new ClassificationCommand(FineId), Ct),
            await dispatcher.SendAsync(new DeadlineCheckCommand(FineId), Ct),
            await dispatcher.SendAsync(new RoutingCommand(FineId), Ct),
        ];

        Assert.Equal(
            ["Registered", "Identified", "Identified", "Classified", "WithinDeadline", "DriverNomination"],
            results.Select(result => result.Outcome));
        Assert.Equal([FineId], _fines.Completed);
        Assert.Equal(6, _uow.Commits);
    }

    [Fact]
    public async Task Capture_with_invalid_intake_is_rejected_by_the_decorator_and_persists_nothing()
    {
        using var provider = BuildProvider();

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            Send(provider, new CaptureCommand(FineId, ValidIntake() with { LicensePlate = "INVALID" })));

        Assert.Contains(error.Errors, failure => failure.PropertyName.EndsWith(nameof(FineIntake.LicensePlate), StringComparison.Ordinal));
        Assert.Empty(_fines.Fines);
        Assert.Equal(0, _uow.Commits);
    }

    [Fact]
    public async Task Capture_without_intake_is_rejected()
    {
        using var provider = BuildProvider();

        await Assert.ThrowsAsync<ValidationException>(() => Send(provider, new CaptureCommand(FineId, null!)));
    }

    public static TheoryData<IFineStepCommand> CommandsWithEmptyFineId() =>
    [
        new CaptureCommand(Guid.Empty, ValidIntake()),
        new VehicleIdentificationCommand(Guid.Empty),
        new DriverIdentificationCommand(Guid.Empty),
        new ClassificationCommand(Guid.Empty),
        new DeadlineCheckCommand(Guid.Empty),
        new RoutingCommand(Guid.Empty),
    ];

    [Theory]
    [MemberData(nameof(CommandsWithEmptyFineId))]
    public async Task Every_step_command_rejects_empty_fine_id(IFineStepCommand command)
    {
        using var provider = BuildProvider();

        var error = await Assert.ThrowsAsync<ValidationException>(() => Send(provider, command));

        Assert.Contains(error.Errors, failure => failure.PropertyName == nameof(IFineStepCommand.FineId));
        Assert.Equal(0, _uow.Commits);
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IFineRepository>(_fines);
        services.AddSingleton<IInfractionTypeRepository>(_types);
        services.AddSingleton<IUnitOfWork>(_uow);
        services.AddSingleton<IVehicleClient>(_vehicles);
        services.AddSingleton<IRentalClient>(_rentals);
        services.AddSingleton<IUserClient>(_users);
        services.AddPipelineSteps();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static async Task<StepResult> Send(ServiceProvider provider, ICommand<StepResult> command)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ICommandDispatcher>().SendAsync(command, Ct);
    }
}
