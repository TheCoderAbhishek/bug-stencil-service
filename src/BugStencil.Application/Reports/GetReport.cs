using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Application.Reports;

public sealed record GetReport(long ReportId) : IRequest<ReportDetailDto>;

public sealed class GetReportHandler(IAppDbContext db, ICurrentUser user) : IRequestHandler<GetReport, ReportDetailDto>
{
    public async Task<ReportDetailDto> Handle(GetReport request, CancellationToken cancellationToken)
    {
        var found = await db.OwnedReportsOf(user).AsNoTracking()
            .Where(r => r.Id == request.ReportId)
            .Join(db.Projects, r => r.ProjectId, p => p.Id, (r, p) => new
            {
                Report = r,
                ProjectName = p.Name,
                HasScreenshot = r.Screenshot != null,
            })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFoundException.Resource();

        return ReportDetailDto.From(found.Report, found.ProjectName, found.HasScreenshot);
    }
}
