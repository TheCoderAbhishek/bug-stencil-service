using System.Globalization;
using BugStencil.Application.Abstractions;
using BugStencil.Application.Behaviors;
using BugStencil.Application.Errors;
using BugStencil.Domain.Reports;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Application.Reports;

public sealed record ListReports(Guid? ProjectId, string? Status, string? Severity, int Page, int PageSize)
    : IRequest<ReportPageDto>
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
}

public sealed class ListReportsValidator : AbstractValidator<ListReports>
{
    public ListReportsValidator()
    {
        RuleFor(x => x.Status).OptionalName<ListReports, ReportStatus>("Status");
        RuleFor(x => x.Severity).OptionalName<ListReports, Severity>("Severity");
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1)
            .WithErrorCode(FieldCodes.Range).WithMessage("Page must be 1 or higher.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, ListReports.MaxPageSize)
            .WithErrorCode(FieldCodes.Range).WithMessage($"Page size must be from 1 to {ListReports.MaxPageSize}.");
    }
}

public sealed class ListReportsHandler(IAppDbContext db, ICurrentUser user) : IRequestHandler<ListReports, ReportPageDto>
{
    public async Task<ReportPageDto> Handle(ListReports request, CancellationToken cancellationToken)
    {
        var reports = db.OwnedReportsOf(user).AsNoTracking();
        if (request.ProjectId is { } projectId)
        {
            reports = reports.Where(r => r.ProjectId == projectId);
        }

        if (request.Severity is not null)
        {
            var severity = EnumNames.Parse<Severity>(request.Severity);
            reports = reports.Where(r => r.Severity == severity);
        }

        var byStatus = await reports
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, cancellationToken);

        var total = byStatus.Values.Sum();
        if (request.Status is not null)
        {
            var status = EnumNames.Parse<ReportStatus>(request.Status);
            reports = reports.Where(r => r.Status == status);
            total = byStatus.GetValueOrDefault(status);
        }

        var skip = (request.Page - 1L) * request.PageSize;
        IReadOnlyList<ReportListItemDto> items = skip >= total
            ? []
            : await LoadPageAsync(reports, (int)skip, request.PageSize, cancellationToken);

        var counts = new StatusCountsDto(
            byStatus.GetValueOrDefault(ReportStatus.Open),
            byStatus.GetValueOrDefault(ReportStatus.InProgress),
            byStatus.GetValueOrDefault(ReportStatus.Resolved),
            byStatus.GetValueOrDefault(ReportStatus.Closed));

        return new ReportPageDto(items, total, request.Page, request.PageSize, counts);
    }

    private async Task<IReadOnlyList<ReportListItemDto>> LoadPageAsync(
        IQueryable<BugReport> reports, int skip, int take, CancellationToken cancellationToken)
    {
        var rows = await reports
            .OrderByDescending(r => r.CreatedUtc).ThenByDescending(r => r.Id)
            .Skip(skip).Take(take)
            .Join(db.Projects, r => r.ProjectId, p => p.Id, (r, p) => new
            {
                r.Id,
                r.ProjectId,
                ProjectName = p.Name,
                r.Title,
                r.Severity,
                r.Status,
                r.Score,
                r.CreatedUtc,
            })
            .OrderByDescending(r => r.CreatedUtc).ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken);

        return [.. rows.Select(r => new ReportListItemDto(
            r.Id.ToString(CultureInfo.InvariantCulture),
            BugReport.ToReference(r.Id),
            r.ProjectId,
            r.ProjectName,
            r.Title,
            r.Severity,
            r.Status,
            r.Score,
            r.CreatedUtc))];
    }
}
