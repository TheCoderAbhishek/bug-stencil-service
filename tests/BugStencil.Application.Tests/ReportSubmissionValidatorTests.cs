using BugStencil.Application.Errors;
using BugStencil.Application.Intake;

namespace BugStencil.Application.Tests;

public class ReportSubmissionValidatorTests
{
    private static readonly ReportSubmission Valid = new(
        Guid.NewGuid(), "Pay button freezes", "Cart stays open.", "/checkout", "High", "Always",
        ["Open cart", "Tap Pay"], "Button freezes.", "Payment page opens.",
        new DeviceSubmission("Chrome", "Android", 412, 915, true));

    private readonly ReportSubmissionValidator _validator = new();

    [Fact]
    public void The_worked_example_is_valid() => Assert.Empty(Errors(Valid));

    [Fact]
    public void Optional_answers_can_be_left_out() =>
        Assert.Empty(Errors(Valid with { PageUrl = null, Expected = "  ", Environment = null, Frequency = "Unknown" }));

    [Fact]
    public void An_empty_report_names_every_required_field()
    {
        var errors = Errors(new ReportSubmission(null, null, null, null, null, null, null, null, null, null));

        Assert.Equal(
            ["Actual", "Description", "Frequency", "Severity", "Steps", "SubmissionId", "Title"],
            errors.Select(e => e.Field).Order());
        Assert.All(errors, e => Assert.Equal(FieldCodes.Required, e.Code));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void Title_length_is_5_to_120(int length, bool valid) =>
        Expect(Valid with { Title = Text(length) }, "Title", FieldCodes.Length, valid);

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(2000, true)]
    [InlineData(2001, false)]
    public void Description_length_is_5_to_2000(int length, bool valid) =>
        Expect(Valid with { Description = Text(length) }, "Description", FieldCodes.Length, valid);

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(1500, true)]
    [InlineData(1501, false)]
    public void Actual_length_is_5_to_1500(int length, bool valid) =>
        Expect(Valid with { Actual = Text(length) }, "Actual", FieldCodes.Length, valid);

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(1500, true)]
    [InlineData(1501, false)]
    public void Expected_length_is_3_to_1500(int length, bool valid) =>
        Expect(Valid with { Expected = Text(length) }, "Expected", FieldCodes.Length, valid);

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Step_length_is_2_to_300(int length, bool valid) =>
        Expect(Valid with { Steps = ["Open cart", " ", Text(length)] }, "Steps[2]", FieldCodes.Length, valid);

    [Fact]
    public void Up_to_20_steps_are_accepted_and_blank_rows_do_not_count()
    {
        string?[] twenty = [.. Enumerable.Repeat("Tap", 20), "", null];
        Assert.Empty(Errors(Valid with { Steps = twenty }));
        Expect(Valid with { Steps = [.. twenty, "Tap"] }, "Steps", FieldCodes.Count, valid: false);
        Expect(Valid with { Steps = ["", "  ", null] }, "Steps", FieldCodes.Required, valid: false);
    }

    [Theory]
    [InlineData("high")]
    [InlineData("2")]
    [InlineData("Low,High")]
    [InlineData("Urgent")]
    public void Unknown_severity_is_refused(string value) =>
        Expect(Valid with { Severity = value }, "Severity", FieldCodes.NotAllowed, valid: false);

    [Theory]
    [InlineData("Never")]
    [InlineData("always")]
    public void Unknown_frequency_is_refused(string value) =>
        Expect(Valid with { Frequency = value }, "Frequency", FieldCodes.NotAllowed, valid: false);

    [Fact]
    public void Unsafe_page_address_is_refused() =>
        Expect(Valid with { PageUrl = "https://a:b@example.com" }, "PageUrl", FieldCodes.InvalidFormat, valid: false);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(32768, true)]
    [InlineData(32769, false)]
    public void Screen_size_is_1_to_32768(int width, bool valid) => Expect(
        Valid with { Environment = Valid.Environment! with { Width = width } }, "Environment.Width", FieldCodes.Range, valid);

    [Fact]
    public void A_confirmed_device_needs_every_detail()
    {
        var errors = Errors(Valid with { Environment = new DeviceSubmission(null, " ", null, null, true) });
        Assert.Equal(
            ["Environment.Browser", "Environment.Height", "Environment.Platform", "Environment.Width"],
            errors.Select(e => e.Field).Order());
    }

    [Fact]
    public void An_unconfirmed_device_can_have_unknown_details() =>
        Assert.Empty(Errors(Valid with { Environment = new DeviceSubmission("Chrome", null, null, null, null) }));

    [Fact]
    public void An_all_zero_submission_id_is_refused() =>
        Expect(Valid with { SubmissionId = Guid.Empty }, "SubmissionId", FieldCodes.Required, valid: false);

    /// <summary>Adds spaces around the text, because length is measured after trimming.</summary>
    private static string Text(int length) => $"  {new string('a', length)}  ";

    private void Expect(ReportSubmission report, string field, string code, bool valid)
    {
        var errors = Errors(report);
        if (valid)
        {
            Assert.Empty(errors);
        }
        else
        {
            Assert.Equal((field, code), Assert.Single(errors));
        }
    }

    private List<(string Field, string Code)> Errors(ReportSubmission report) =>
        [.. _validator.Validate(report).Errors.Select(e => (e.PropertyName, e.ErrorCode))];
}
