using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BugStencil.Application.Reports;

public sealed record ScreenshotFile(byte[] Content, string ContentType);

public sealed record GetScreenshot(long ReportId) : IRequest<ScreenshotFile>;

public sealed partial class GetScreenshotHandler(
    IAppDbContext db, ICurrentUser user, IScreenshotStore store, ILogger<GetScreenshotHandler> logger)
    : IRequestHandler<GetScreenshot, ScreenshotFile>
{
    public async Task<ScreenshotFile> Handle(GetScreenshot request, CancellationToken cancellationToken)
    {
        var image = await db.OwnedReportsOf(user).AsNoTracking()
            .Where(r => r.Id == request.ReportId && r.Screenshot != null)
            .Select(r => new { r.Screenshot!.ObjectKey, r.Screenshot.ContentType })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFoundException.Resource();

        var content = await store.ReadAsync(image.ObjectKey, cancellationToken);
        if (content is null)
        {
            LogImageMissing(request.ReportId, image.ObjectKey);
            throw NotFoundException.Resource();
        }

        return new ScreenshotFile(content, image.ContentType);
    }

    [LoggerMessage(LogLevel.Error, "Report {ReportId} refers to screenshot {ObjectKey}, which is missing from storage.")]
    private partial void LogImageMissing(long reportId, string objectKey);
}
