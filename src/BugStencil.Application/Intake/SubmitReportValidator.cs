using BugStencil.Application.Behaviors;
using BugStencil.Application.Errors;
using BugStencil.Domain.Reports;
using FluentValidation;

namespace BugStencil.Application.Intake;

public sealed class SubmitReportValidator : AbstractValidator<SubmitReport>
{
    public SubmitReportValidator(ReportSubmissionValidator report) =>
        RuleFor(x => x.Report).SetValidator(report).OverridePropertyName(string.Empty);
}

public sealed class ReportSubmissionValidator : AbstractValidator<ReportSubmission>
{
    public ReportSubmissionValidator()
    {
        RuleFor(x => x.SubmissionId)
            .Must(id => id is not null && id != Guid.Empty)
            .WithErrorCode(FieldCodes.Required).WithMessage("Submission ID is required.");

        RuleFor(x => x.Title).RequiredText("Title", ReportLimits.TitleMin, ReportLimits.TitleMax);
        RuleFor(x => x.Description)
            .RequiredText("Description", ReportLimits.DescriptionMin, ReportLimits.DescriptionMax);
        RuleFor(x => x.Actual).RequiredText("What happened", ReportLimits.ActualMin, ReportLimits.ActualMax);
        RuleFor(x => x.Expected)
            .OptionalText("What should have happened", ReportLimits.ExpectedMin, ReportLimits.ExpectedMax);
        RuleFor(x => x.Severity).RequiredName<ReportSubmission, Severity>("Severity");
        RuleFor(x => x.Frequency).RequiredName<ReportSubmission, Frequency>("Frequency");

        RuleFor(x => x.PageUrl)
            .Must(url => PageUrl.TryNormalize(url, out _))
            .WithErrorCode(FieldCodes.InvalidFormat)
            .WithMessage($"Enter an https address or a path that starts with /, up to {ReportLimits.PageUrlMax} characters.");

        RuleFor(x => x.Steps)
            .Cascade(CascadeMode.Stop)
            .Must(steps => ReportSubmission.NonBlankSteps(steps).Any())
            .WithErrorCode(FieldCodes.Required).WithMessage("Add at least one step.")
            .Must(steps => ReportSubmission.NonBlankSteps(steps).Count() <= ReportLimits.StepsMax)
            .WithErrorCode(FieldCodes.Count).WithMessage($"Use at most {ReportLimits.StepsMax} steps.");

        // The index in "steps[2]" is the row the client sent, so the form can highlight it.
        RuleForEach(x => x.Steps)
            .OptionalText("Each step", ReportLimits.StepMin, ReportLimits.StepMax);

        RuleFor(x => x.Environment!).SetValidator(new DeviceSubmissionValidator()).When(x => x.Environment is not null);
    }
}

public sealed class DeviceSubmissionValidator : AbstractValidator<DeviceSubmission>
{
    public DeviceSubmissionValidator()
    {
        RuleFor(x => x.Browser).OptionalText("Browser", 1, ReportLimits.DeviceTextMax);
        RuleFor(x => x.Platform).OptionalText("Platform", 1, ReportLimits.DeviceTextMax);
        RuleFor(x => x.Width).Must(BeMissingOrDimension)
            .WithErrorCode(FieldCodes.Range).WithMessage(DimensionMessage("Width"));
        RuleFor(x => x.Height).Must(BeMissingOrDimension)
            .WithErrorCode(FieldCodes.Range).WithMessage(DimensionMessage("Height"));

        When(x => x.Confirmed == true, () =>
        {
            const string message = "Fill in every device detail to confirm it, or leave the device out.";
            RuleFor(x => x.Browser).Must(text => !string.IsNullOrWhiteSpace(text))
                .WithErrorCode(FieldCodes.Required).WithMessage(message);
            RuleFor(x => x.Platform).Must(text => !string.IsNullOrWhiteSpace(text))
                .WithErrorCode(FieldCodes.Required).WithMessage(message);
            RuleFor(x => x.Width).NotNull().WithErrorCode(FieldCodes.Required).WithMessage(message);
            RuleFor(x => x.Height).NotNull().WithErrorCode(FieldCodes.Required).WithMessage(message);
        });
    }

    private static bool BeMissingOrDimension(int? value) => value is null || DeviceEnvironment.IsDimension(value);

    private static string DimensionMessage(string label) =>
        $"{label} must be from {ReportLimits.DimensionMin} to {ReportLimits.DimensionMax}.";
}
