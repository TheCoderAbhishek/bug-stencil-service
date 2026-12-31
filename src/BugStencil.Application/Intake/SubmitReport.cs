using BugStencil.Application.Behaviors;
using BugStencil.Domain.Reports;
using MediatR;

namespace BugStencil.Application.Intake;

/// <summary>The report part of an intake request, exactly as the client sent it.</summary>
public sealed record ReportSubmission(
    Guid? SubmissionId,
    string? Title,
    string? Description,
    string? PageUrl,
    string? Severity,
    string? Frequency,
    IReadOnlyList<string?>? Steps,
    string? Actual,
    string? Expected,
    DeviceSubmission? Environment)
{
    /// <summary>Trims everything and drops blank steps. Call only after validation.</summary>
    internal ReportContent ToContent()
    {
        Domain.Reports.PageUrl.TryNormalize(PageUrl, out var pageUrl);
        return new ReportContent(
            Title!.Trim(),
            Description!.Trim(),
            pageUrl,
            [.. NonBlankSteps(Steps)],
            NullIfBlank(Expected),
            Actual!.Trim(),
            EnumNames.Parse<Severity>(Severity),
            EnumNames.Parse<Frequency>(Frequency),
            Environment is null
                ? DeviceEnvironment.None
                : new DeviceEnvironment(
                    NullIfBlank(Environment.Browser),
                    NullIfBlank(Environment.Platform),
                    Environment.Width,
                    Environment.Height,
                    Environment.Confirmed ?? false));
    }

    internal static IEnumerable<string> NonBlankSteps(IReadOnlyList<string?>? steps) =>
        (steps ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim());

    private static string? NullIfBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>Device details. Send null instead of this object when the reporter leaves them out.</summary>
public sealed record DeviceSubmission(string? Browser, string? Platform, int? Width, int? Height, bool? Confirmed);

public sealed record ReceiptDto(string Reference, int Score);

/// <param name="Receipt">What the reporter sees.</param>
/// <param name="IsNew">False when this submission had already been accepted.</param>
public sealed record SubmitReportResult(ReceiptDto Receipt, bool IsNew);

public sealed record SubmitReport(string? Token, ReportSubmission Report, byte[]? Screenshot) : IRequest<SubmitReportResult>;
