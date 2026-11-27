using Fines.Application.Steps.Capture;

namespace Fines.Application.Ports;

/// <summary>
/// Reads the raw intake payload stored by <c>/intake</c>. Used only by the shared <c>StepExecutor</c>
/// to build <see cref="CaptureCommand"/>, inside the timed transaction of Step 1, identically in
/// E1/E2/E3 (Tech Lead decision, DEV_REPORT §3.2.4).
/// </summary>
public interface IFineIntakeReader
{
    /// <exception cref="InvalidOperationException">No fine with <paramref name="fineId"/> (defect).</exception>
    Task<FineIntake> GetAsync(Guid fineId, CancellationToken ct);
}
