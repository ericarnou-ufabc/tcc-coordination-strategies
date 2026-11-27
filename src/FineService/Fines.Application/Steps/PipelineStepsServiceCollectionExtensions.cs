using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Steps.Capture;
using Fines.Application.Steps.Classification;
using Fines.Application.Steps.DeadlineCheck;
using Fines.Application.Steps.DriverIdentification;
using Fines.Application.Steps.Routing;
using Fines.Application.Steps.VehicleIdentification;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Fines.Application.Steps;

/// <summary>
/// Explicit registration of the six steps (handlers, validators, dispatcher). Called once by the
/// composition root for every strategy: the steps are the same code in E1, E2 and E3.
/// </summary>
public static class PipelineStepsServiceCollectionExtensions
{
    public static IServiceCollection AddPipelineSteps(this IServiceCollection services)
    {
        services.AddCommandDispatcher();

        services.AddCommandHandler<CaptureCommand, StepResult, CaptureCommandHandler>();
        services.AddCommandHandler<VehicleIdentificationCommand, StepResult, VehicleIdentificationCommandHandler>();
        services.AddCommandHandler<DriverIdentificationCommand, StepResult, DriverIdentificationCommandHandler>();
        services.AddCommandHandler<ClassificationCommand, StepResult, ClassificationCommandHandler>();
        services.AddCommandHandler<DeadlineCheckCommand, StepResult, DeadlineCheckCommandHandler>();
        services.AddCommandHandler<RoutingCommand, StepResult, RoutingCommandHandler>();

        // Validators are stateless: one instance each, shared by all scopes.
        services.AddSingleton<IValidator<FineIntake>, FineIntakeValidator>();
        services.AddSingleton<IValidator<CaptureCommand>, CaptureCommandValidator>();
        services.AddSingleton<IValidator<VehicleIdentificationCommand>, VehicleIdentificationCommandValidator>();
        services.AddSingleton<IValidator<DriverIdentificationCommand>, DriverIdentificationCommandValidator>();
        services.AddSingleton<IValidator<ClassificationCommand>, ClassificationCommandValidator>();
        services.AddSingleton<IValidator<DeadlineCheckCommand>, DeadlineCheckCommandValidator>();
        services.AddSingleton<IValidator<RoutingCommand>, RoutingCommandValidator>();

        return services;
    }
}
