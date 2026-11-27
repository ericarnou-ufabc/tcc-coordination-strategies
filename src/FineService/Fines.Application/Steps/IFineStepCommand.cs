using BuildingBlocks.Commands;
using Fines.Application.Pipeline;

namespace Fines.Application.Steps;

/// <summary>Command of one pipeline step for one fine; every step returns a <see cref="StepResult"/>.</summary>
public interface IFineStepCommand : ICommand<StepResult>
{
    Guid FineId { get; }
}
