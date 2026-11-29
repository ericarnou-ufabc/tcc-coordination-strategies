using Fines.Application.Pipeline;
using Fines.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fines.Infrastructure.Coordination;

/// <summary>
/// The single code path that writes <c>orchestration_state</c> (SENIOR_DEVELOPER.md §4.5): used by the E1
/// workers after each step and, in slice 3, by the E2 response consumer inside its own transaction.
/// Not used by E3 (no central state).
/// </summary>
public static class OrchestrationState
{
    public static Task RecordAsync(FinesDbContext db, Guid fineId, StepResult result, PipelineStep? next, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        int? nextStep = next is null ? null : (int)next.Value;
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO orchestration_state (fine_id, last_step, last_outcome, next_step)
            VALUES ({fineId}, {(int)result.Step}, {result.Outcome}, {nextStep})
            ON CONFLICT (fine_id) DO UPDATE
            SET last_step = EXCLUDED.last_step, last_outcome = EXCLUDED.last_outcome, next_step = EXCLUDED.next_step
            """,
            ct);
    }
}
