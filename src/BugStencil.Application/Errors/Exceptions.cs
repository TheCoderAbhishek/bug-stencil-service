using BugStencil.Domain.Reports;

namespace BugStencil.Application.Errors;

/// <summary>An expected failure with a stable code. The API turns it into a ProblemDetails response.</summary>
public abstract class RequestFailedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class NotFoundException(string code, string message) : RequestFailedException(code, message)
{
    /// <summary>Same answer for a missing object and for someone else's object.</summary>
    public static NotFoundException Resource() => new(ErrorCodes.NotFound, "This item does not exist or is not available.");

    public static NotFoundException Link() =>
        new(ErrorCodes.LinkUnavailable, "This reporting link is not available. Ask the sender for a new one.");
}

public sealed record FieldError(string Field, string Code, string Message);

public sealed class RequestInvalidException(IReadOnlyList<FieldError> errors)
    : RequestFailedException(ErrorCodes.ValidationFailed, "Some answers need attention.")
{
    public IReadOnlyList<FieldError> Errors { get; } = errors;
}

public sealed class ScreenshotRejectedException(string code, string message) : RequestFailedException(code, message)
{
    public static ScreenshotRejectedException TooLarge() =>
        new(ErrorCodes.ScreenshotTooLarge, "The screenshot is larger than 5 MiB.");

    public static ScreenshotRejectedException UnsupportedType() =>
        new(ErrorCodes.ScreenshotTypeUnsupported, "The screenshot must be a PNG or JPEG image.");

    public static ScreenshotRejectedException Unreadable() =>
        new(ErrorCodes.ScreenshotUnreadable, "The screenshot is damaged or incomplete.");

    public static ScreenshotRejectedException DimensionsTooLarge() =>
        new(ErrorCodes.ScreenshotDimensionsTooLarge, "The screenshot has more than 12 megapixels.");
}

/// <summary>A status change could not be applied. Carries what the client needs to reload.</summary>
public sealed class StatusConflictException(string code, string message, ReportStatus currentStatus, byte[] currentVersion)
    : RequestFailedException(code, message)
{
    public ReportStatus CurrentStatus { get; } = currentStatus;

    public string CurrentVersion { get; } = Convert.ToBase64String(currentVersion);
}

public sealed class ConflictException(string code, string message) : RequestFailedException(code, message);

public sealed class SignInFailedException()
    : RequestFailedException(ErrorCodes.InvalidCredentials, "The email or password is not correct.");
