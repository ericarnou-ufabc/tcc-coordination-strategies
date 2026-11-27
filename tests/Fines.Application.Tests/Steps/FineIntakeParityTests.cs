using Fines.Application.Steps.Capture;
using Fines.Domain;

namespace Fines.Application.Tests.Steps;

/// <summary>
/// Validator/domain parity (QA review of PR #11): every intake accepted by
/// <see cref="FineIntakeValidator"/> must build a <see cref="Fine"/> without throwing, so the Capture
/// handler's "not validated" defect path cannot be reached by drift between the two.
/// </summary>
public sealed class FineIntakeParityTests
{
    private static readonly DateTimeOffset At = StepTestData.OccurredAt;

    public static TheoryData<FineIntake> AcceptedIntakes() =>
    [
        StepTestData.ValidIntake(),
        StepTestData.ValidIntake() with { LicensePlate = "abc-1d23" },
        StepTestData.ValidIntake() with { LicensePlate = "ABC1234" },
        StepTestData.ValidIntake() with { LicensePlate = "\tABC 1234\r\n" },
        StepTestData.ValidIntake() with { IssuingAuthority = " detrsp ", NoticeNumber = "a123456" },
        StepTestData.ValidIntake() with { IssuingAuthority = "A", NoticeNumber = "1" },
        StepTestData.ValidIntake() with { IssuingAuthority = "A123456789", NoticeNumber = "A1234567890123456789" },
        StepTestData.ValidIntake() with { Location = new string('a', FineIntakeValidator.MaxLocationLength) },
        StepTestData.ValidIntake() with { OccurredAt = At, NotifiedAt = At, DeliveredAt = At },
        StepTestData.ValidIntake() with { InfractionCode = "0000-0" },
    ];

    [Theory]
    [MemberData(nameof(AcceptedIntakes))]
    public void Accepted_intake_builds_a_fine(FineIntake intake)
    {
        Assert.True(new FineIntakeValidator().Validate(intake).IsValid);

        Assert.True(InfractionNotice.TryCreate(intake.IssuingAuthority, intake.NoticeNumber, out var notice));
        var fine = Fine.Receive(
            StepTestData.FineId,
            notice,
            LicensePlate.Parse(intake.LicensePlate!),
            intake.InfractionCode!,
            intake.OccurredAt!.Value,
            intake.Location!,
            intake.NotifiedAt!.Value,
            intake.DeliveredAt!.Value);

        Assert.Equal(StepTestData.FineId, fine.Id);
    }
}
