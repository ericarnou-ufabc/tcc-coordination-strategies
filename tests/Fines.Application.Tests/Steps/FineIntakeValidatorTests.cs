using Fines.Application.Steps.Capture;

namespace Fines.Application.Tests.Steps;

public sealed class FineIntakeValidatorTests
{
    private readonly FineIntakeValidator _validator = new();

    [Fact]
    public void Valid_intake_passes()
    {
        Assert.True(_validator.Validate(StepTestData.ValidIntake()).IsValid);
    }

    [Fact]
    public void Equal_instants_pass()
    {
        var at = StepTestData.OccurredAt;

        Assert.True(_validator.Validate(StepTestData.ValidIntake() with { NotifiedAt = at, DeliveredAt = at }).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A-1")]
    [InlineData("A12345678901234567890")] // 21 chars
    public void Invalid_notice_number_fails(string? value)
    {
        AssertFailsOn(StepTestData.ValidIntake() with { NoticeNumber = value }, nameof(FineIntake.NoticeNumber));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("DET-SP")]
    [InlineData("A1234567890")] // 11 chars
    public void Invalid_issuing_authority_fails(string? value)
    {
        AssertFailsOn(StepTestData.ValidIntake() with { IssuingAuthority = value }, nameof(FineIntake.IssuingAuthority));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AB12345")]
    [InlineData("ABC12345")]
    public void Invalid_license_plate_fails(string? value)
    {
        AssertFailsOn(StepTestData.ValidIntake() with { LicensePlate = value }, nameof(FineIntake.LicensePlate));
    }

    [Theory]
    [InlineData("abc-1d23")] // normalized by LicensePlate
    [InlineData("ABC1234")]
    public void Plate_accepted_by_LicensePlate_passes(string value)
    {
        Assert.True(_validator.Validate(StepTestData.ValidIntake() with { LicensePlate = value }).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7455")]
    [InlineData("7455-00")]
    [InlineData("7455-0\n")]
    public void Invalid_infraction_code_fails(string? value)
    {
        AssertFailsOn(StepTestData.ValidIntake() with { InfractionCode = value }, nameof(FineIntake.InfractionCode));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_location_fails(string? value)
    {
        AssertFailsOn(StepTestData.ValidIntake() with { Location = value }, nameof(FineIntake.Location));
    }

    [Fact]
    public void Location_up_to_200_chars_passes_and_201_fails()
    {
        Assert.True(_validator.Validate(StepTestData.ValidIntake() with { Location = new string('a', 200) }).IsValid);
        AssertFailsOn(StepTestData.ValidIntake() with { Location = new string('a', 201) }, nameof(FineIntake.Location));
    }

    [Fact]
    public void Missing_occurred_at_fails()
    {
        AssertFailsOn(StepTestData.ValidIntake() with { OccurredAt = null }, nameof(FineIntake.OccurredAt));
    }

    [Fact]
    public void Missing_notified_at_fails()
    {
        AssertFailsOn(StepTestData.ValidIntake() with { NotifiedAt = null }, nameof(FineIntake.NotifiedAt));
    }

    [Fact]
    public void Missing_delivered_at_fails()
    {
        AssertFailsOn(StepTestData.ValidIntake() with { DeliveredAt = null }, nameof(FineIntake.DeliveredAt));
    }

    [Fact]
    public void Notification_before_occurrence_fails()
    {
        var intake = StepTestData.ValidIntake() with { NotifiedAt = StepTestData.OccurredAt.AddTicks(-1) };

        AssertFailsOn(intake, nameof(FineIntake.NotifiedAt));
    }

    [Fact]
    public void Delivery_before_notification_fails()
    {
        var intake = StepTestData.ValidIntake() with { DeliveredAt = StepTestData.NotifiedAt.AddTicks(-1) };

        AssertFailsOn(intake, nameof(FineIntake.DeliveredAt));
    }

    private void AssertFailsOn(FineIntake intake, string property)
    {
        var result = _validator.Validate(intake);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, failure => failure.PropertyName == property);
    }
}
