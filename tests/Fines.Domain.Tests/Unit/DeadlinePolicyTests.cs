namespace Fines.Domain.Tests.Unit;

public sealed class DeadlinePolicyTests
{
    private static readonly DateTimeOffset NotifiedAt = new(2026, 10, 1, 12, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateTimeOffset Deadline = NotifiedAt.AddDays(30);

    [Fact]
    public void Nomination_period_is_30_days_and_near_threshold_is_5_days()
    {
        Assert.Equal(TimeSpan.FromDays(30), DeadlinePolicy.NominationPeriod);
        Assert.Equal(TimeSpan.FromDays(5), DeadlinePolicy.NearDeadlineThreshold);
    }

    [Fact]
    public void Delivered_on_notification_instant_is_within_deadline()
    {
        Assert.Equal(DeadlineCheckOutcome.WithinDeadline, DeadlinePolicy.Evaluate(NotifiedAt, NotifiedAt));
    }

    [Fact]
    public void Remaining_one_tick_more_than_5_days_is_within_deadline()
    {
        var deliveredAt = Deadline - TimeSpan.FromDays(5) - TimeSpan.FromTicks(1);

        Assert.Equal(DeadlineCheckOutcome.WithinDeadline, DeadlinePolicy.Evaluate(NotifiedAt, deliveredAt));
    }

    [Fact]
    public void Remaining_exactly_5_days_is_near_deadline()
    {
        var deliveredAt = Deadline - TimeSpan.FromDays(5);

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, DeadlinePolicy.Evaluate(NotifiedAt, deliveredAt));
    }

    [Fact]
    public void Remaining_one_tick_is_near_deadline()
    {
        var deliveredAt = Deadline - TimeSpan.FromTicks(1);

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, DeadlinePolicy.Evaluate(NotifiedAt, deliveredAt));
    }

    [Fact]
    public void Remaining_exactly_zero_is_expired()
    {
        Assert.Equal(DeadlineCheckOutcome.Expired, DeadlinePolicy.Evaluate(NotifiedAt, Deadline));
    }

    [Fact]
    public void Delivered_after_deadline_is_expired()
    {
        Assert.Equal(DeadlineCheckOutcome.Expired, DeadlinePolicy.Evaluate(NotifiedAt, Deadline.AddTicks(1)));
    }

    [Fact]
    public void Offsets_do_not_change_the_result()
    {
        // Same instant as Deadline - 5 days, expressed in UTC.
        var deliveredAtUtc = (Deadline - TimeSpan.FromDays(5)).ToUniversalTime();

        Assert.Equal(DeadlineCheckOutcome.NearDeadline, DeadlinePolicy.Evaluate(NotifiedAt, deliveredAtUtc));
    }
}
