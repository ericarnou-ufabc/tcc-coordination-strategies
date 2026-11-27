namespace Fines.Domain;

/// <summary>
/// Driver nomination deadline (ADR 0010, R6). The reference instant is the payload's
/// <c>deliveredAt</c>, never the current time, so the outcome does not depend on when or in
/// which strategy the step runs.
/// </summary>
public static class DeadlinePolicy
{
    /// <summary>Nomination period counted from the notice of infraction (calendar days).</summary>
    public static readonly TimeSpan NominationPeriod = TimeSpan.FromDays(30);

    /// <summary>Remaining time at or below which the fine is <see cref="DeadlineCheckOutcome.NearDeadline"/>.</summary>
    public static readonly TimeSpan NearDeadlineThreshold = TimeSpan.FromDays(5);

    public static DeadlineCheckOutcome Evaluate(DateTimeOffset notifiedAt, DateTimeOffset deliveredAt)
    {
        var remaining = notifiedAt + NominationPeriod - deliveredAt;

        if (remaining <= TimeSpan.Zero)
        {
            return DeadlineCheckOutcome.Expired;
        }

        return remaining <= NearDeadlineThreshold
            ? DeadlineCheckOutcome.NearDeadline
            : DeadlineCheckOutcome.WithinDeadline;
    }
}
