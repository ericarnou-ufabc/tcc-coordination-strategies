using BuildingBlocks.Commands;
using Fines.Application.Pipeline;
using Fines.Application.Ports;
using Fines.Domain;

namespace Fines.Application.Steps.Capture;

/// <summary>
/// Step 1 (R2, R4): builds the fine from the validated intake, decides Registered/Duplicate and
/// persists the parsed fine. An unknown infraction code is a defect, not an outcome (reference data
/// and load come from the same seed).
/// </summary>
public sealed class CaptureCommandHandler(IFineRepository fines, IInfractionTypeRepository types, IUnitOfWork uow)
    : ICommandHandler<CaptureCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(CaptureCommand command, CancellationToken ct)
    {
        var intake = command.Intake;

        // Formats were validated by the decorator (FineIntakeValidator); failures here are defects.
        if (!InfractionNotice.TryCreate(intake.IssuingAuthority, intake.NoticeNumber, out var notice))
        {
            throw new InvalidOperationException($"Fine {command.FineId}: notice not validated.");
        }

        var infractionCode = intake.InfractionCode!;
        _ = await types.FindAsync(infractionCode, ct)
            ?? throw new InvalidOperationException($"Fine {command.FineId}: unknown infraction code '{infractionCode}'.");

        var fine = Fine.Receive(
            command.FineId,
            notice,
            LicensePlate.Parse(intake.LicensePlate!),
            infractionCode,
            intake.OccurredAt!.Value,
            intake.Location!,
            intake.NotifiedAt!.Value,
            intake.DeliveredAt!.Value);

        var earlierExists = await fines.ExistsEarlierWithSameNoticeAsync(fine.Id, notice, ct);
        var outcome = fine.Capture(earlierExists);

        fines.Register(fine);
        await uow.CommitAsync(ct);
        return StepResult.From(PipelineStep.Capture, outcome);
    }
}
