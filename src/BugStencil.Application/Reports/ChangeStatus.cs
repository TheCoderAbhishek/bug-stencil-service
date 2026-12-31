using BugStencil.Application.Abstractions;
using BugStencil.Application.Behaviors;
using BugStencil.Application.Errors;
using BugStencil.Domain.Reports;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Application.Reports;

/// <param name="Version">The version the client last saw, as base64.</param>
public sealed record ChangeStatus(long ReportId, string? Status, string? Version) : IRequest<ReportDetailDto>;

public sealed class ChangeStatusValidator : AbstractValidator<ChangeStatus>
{
    private const int RowVersionBytes = 8;

    public ChangeStatusValidator()
    {
        RuleFor(x => x.Status).RequiredName<ChangeStatus, ReportStatus>("Status");
        RuleFor(x => x.Version).Cascade(CascadeMode.Stop)
            .Must(version => !string.IsNullOrEmpty(version))
            .WithErrorCode(FieldCodes.Required).WithMessage("Version is required.")
            .Must(IsRowVersion)
            .WithErrorCode(FieldCodes.InvalidFormat).WithMessage("Version is not valid.");
    }

    private static bool IsRowVersion(string? text)
    {
        Span<byte> buffer = stackalloc byte[RowVersionBytes];
        return Convert.TryFromBase64String(text!, buffer, out var written) && written == RowVersionBytes;
    }
}

public sealed class ChangeStatusHandler(IAppDbContext db, ICurrentUser user, ISender sender, TimeProvider clock)
    : IRequestHandler<ChangeStatus, ReportDetailDto>
{
    public async Task<ReportDetailDto> Handle(ChangeStatus request, CancellationToken cancellationToken)
    {
        var target = EnumNames.Parse<ReportStatus>(request.Status);
        var expectedVersion = Convert.FromBase64String(request.Version!);

        var report = await db.OwnedReportsOf(user)
            .SingleOrDefaultAsync(r => r.Id == request.ReportId, cancellationToken)
            ?? throw NotFoundException.Resource();

        if (!report.Version.AsSpan().SequenceEqual(expectedVersion))
        {
            throw Stale(report.Status, report.Version);
        }

        // Repeating the current status with a valid version changes nothing.
        if (report.Status != target)
        {
            if (!report.TryMoveTo(target, clock.UtcNowMilliseconds()))
            {
                throw new StatusConflictException(
                    ErrorCodes.InvalidTransition,
                    "The report cannot move to that status from its current one.",
                    report.Status,
                    report.Version);
            }

            await SaveAsync(request.ReportId, cancellationToken);
        }

        return await sender.Send(new GetReport(request.ReportId), cancellationToken);
    }

    private async Task SaveAsync(long reportId, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone saved between our read and our write.
            var current = await db.OwnedReportsOf(user).AsNoTracking()
                .Where(r => r.Id == reportId)
                .Select(r => new { r.Status, r.Version })
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw NotFoundException.Resource();
            throw Stale(current.Status, current.Version);
        }
    }

    private static StatusConflictException Stale(ReportStatus status, byte[] version) => new(
        ErrorCodes.StaleVersion, "The report changed after you opened it. Check the latest status and try again.", status, version);
}
