using System.Globalization;
using BugStencil.Domain.Reports;

namespace BugStencil.Application.Reports;

/// <summary>One row of the inbox. The ID is a string so JavaScript never rounds it.</summary>
public sealed record ReportListItemDto(
    string Id,
    string Reference,
    Guid ProjectId,
    string ProjectName,
    string Title,
    Severity Severity,
    ReportStatus Status,
    int Score,
    DateTime CreatedUtc);

/// <summary>Reports per status after the project and severity filters, and before the status filter.</summary>
public sealed record StatusCountsDto(int Open, int InProgress, int Resolved, int Closed);

public sealed record ReportPageDto(
    IReadOnlyList<ReportListItemDto> Items, int Total, int Page, int PageSize, StatusCountsDto Counts);

public sealed record EnvironmentDto(string? Browser, string? Platform, int? Width, int? Height, bool Confirmed);

/// <param name="Version">Send this back when changing the status.</param>
public sealed record ReportDetailDto(
    string Id,
    string Reference,
    Guid ProjectId,
    string ProjectName,
    string Title,
    string Description,
    string? PageUrl,
    Severity Severity,
    Frequency Frequency,
    IReadOnlyList<string> Steps,
    string? Expected,
    string Actual,
    EnvironmentDto Environment,
    ReportStatus Status,
    int Score,
    bool HasScreenshot,
    DateTime CreatedUtc,
    DateTime UpdatedUtc,
    string Version)
{
    internal static ReportDetailDto From(BugReport report, string projectName, bool hasScreenshot) => new(
        report.Id.ToString(CultureInfo.InvariantCulture),
        report.Reference,
        report.ProjectId,
        projectName,
        report.Title,
        report.Description,
        report.PageUrl,
        report.Severity,
        report.Frequency,
        report.Steps,
        report.Expected,
        report.Actual,
        new EnvironmentDto(report.Browser, report.Platform, report.Width, report.Height, report.Confirmed),
        report.Status,
        report.Score,
        hasScreenshot,
        report.CreatedUtc,
        report.UpdatedUtc,
        Convert.ToBase64String(report.Version));
}
