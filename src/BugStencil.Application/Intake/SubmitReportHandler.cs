using System.Data;
using System.Security.Cryptography;
using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using BugStencil.Domain.Projects;
using BugStencil.Domain.Reports;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BugStencil.Application.Intake;

/// <summary>
/// Accepts one report. The image goes to storage first, then the report and image details are saved in one
/// transaction. If that fails, the new image is removed again.
/// </summary>
public sealed partial class SubmitReportHandler(
    IAppDbContext db,
    IScreenshotStore store,
    IImageProcessor images,
    TimeProvider clock,
    ILogger<SubmitReportHandler> logger) : IRequestHandler<SubmitReport, SubmitReportResult>
{
    public async Task<SubmitReportResult> Handle(SubmitReport request, CancellationToken cancellationToken)
    {
        if (!LinkToken.TryParse(request.Token, out var token))
        {
            throw NotFoundException.Link();
        }

        var linkHash = token.Hash;
        var submissionId = request.Report.SubmissionId!.Value;

        // Check the link and the retry key before doing any work with the file.
        var projectId = await db.Projects.AsNoTracking()
            .Where(p => p.LinkHash == linkHash)
            .Select(p => (Guid?)p.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFoundException.Link();

        if (await FindAcceptedAsync(projectId, submissionId, cancellationToken) is { } earlier)
        {
            return new SubmitReportResult(earlier, IsNew: false);
        }

        var screenshot = await UploadAsync(request.Screenshot, cancellationToken);
        var report = BugReport.Submit(
            projectId, submissionId, request.Report.ToContent(), screenshot, clock.UtcNowMilliseconds());

        return await SaveAsync(report, linkHash, cancellationToken);
    }

    private async Task<Screenshot?> UploadAsync(byte[]? upload, CancellationToken cancellationToken)
    {
        if (upload is null)
        {
            return null;
        }

        var image = await images.ProcessAsync(upload, cancellationToken);
        var objectKey = $"screenshots/{RandomNumberGenerator.GetHexString(64, lowercase: true)}{image.Extension}";

        try
        {
            await store.SaveAsync(objectKey, image.Content, image.ContentType, cancellationToken);
        }
        catch
        {
            // The upload may have finished even though the reply was lost.
            await RemoveImageAsync(objectKey);
            throw;
        }

        return Screenshot.Create(objectKey, image.ContentType, image.Content.Length);
    }

    private async Task<SubmitReportResult> SaveAsync(
        BugReport report, byte[] linkHash, CancellationToken cancellationToken)
    {
        var commitStarted = false;
        try
        {
            // Repeatable read holds the project row until commit, so the link cannot be rotated in between.
            await using var transaction = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);

            var linkStillActive = await db.Projects.AsNoTracking()
                .AnyAsync(p => p.Id == report.ProjectId && p.LinkHash == linkHash, cancellationToken);
            if (!linkStillActive)
            {
                throw NotFoundException.Link();
            }

            db.Reports.Add(report);
            await db.SaveChangesAsync(cancellationToken);

            commitStarted = true;
            await transaction.CommitAsync(cancellationToken);
            return new SubmitReportResult(new ReceiptDto(report.Reference, report.Score), IsNew: true);
        }
        catch (UniqueConstraintException)
        {
            // Another copy of the same submission won the race. Return its receipt.
            await RemoveImageAsync(report.Screenshot?.ObjectKey);
            var winner = await FindAcceptedAsync(report.ProjectId, report.SubmissionId, cancellationToken);
            return winner is null ? throw NotFoundException.Link() : new SubmitReportResult(winner, IsNew: false);
        }
        catch when (commitStarted)
        {
            await SettleUnclearCommitAsync(report);
            throw;
        }
        catch
        {
            await RemoveImageAsync(report.Screenshot?.ObjectKey);
            throw;
        }
    }

    /// <summary>
    /// A commit can succeed even when the connection fails before the answer arrives. Removing the image then
    /// would damage a saved report, so look before deleting.
    /// </summary>
    private async Task SettleUnclearCommitAsync(BugReport report)
    {
        if (report.Screenshot?.ObjectKey is not { } objectKey)
        {
            return;
        }

        bool saved;
        try
        {
            saved = await db.Reports.AnyAsync(
                r => r.Screenshot != null && r.Screenshot.ObjectKey == objectKey, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogImageNeedsReview(exception, objectKey);
            return;
        }

        if (!saved)
        {
            await RemoveImageAsync(objectKey);
        }
    }

    /// <summary>Removes an image without hiding the original failure. A failed removal is logged for review.</summary>
    private async Task RemoveImageAsync(string? objectKey)
    {
        if (objectKey is null)
        {
            return;
        }

        try
        {
            // Not cancellable: the caller may already have disconnected.
            await store.DeleteAsync(objectKey, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogImageNeedsReview(exception, objectKey);
        }
    }

    private async Task<ReceiptDto?> FindAcceptedAsync(
        Guid projectId, Guid submissionId, CancellationToken cancellationToken)
    {
        var found = await db.Reports.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.SubmissionId == submissionId)
            .Select(r => new { r.Id, r.Score })
            .SingleOrDefaultAsync(cancellationToken);

        return found is null ? null : new ReceiptDto(BugReport.ToReference(found.Id), found.Score);
    }

    [LoggerMessage(LogLevel.Error, "Screenshot {ObjectKey} may be left without a report. Review it by hand.")]
    private partial void LogImageNeedsReview(Exception exception, string objectKey);
}
