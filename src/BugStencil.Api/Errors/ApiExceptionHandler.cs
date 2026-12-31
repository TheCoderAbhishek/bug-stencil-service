using System.Data.Common;
using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Api.Errors;

/// <summary>Turns exceptions into ProblemDetails. Stack traces go to the log only.</summary>
internal sealed partial class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            // The client left, so nobody will read a response.
            context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        await Problems.WriteAsync(context, ToProblem(context, exception));
        return true;
    }

    private ProblemDetails ToProblem(HttpContext context, Exception exception)
    {
        switch (exception)
        {
            case RequestInvalidException invalid:
                return Problems.CreateInvalid(context, invalid.Errors);

            case StatusConflictException conflict:
                var problem = Problems.Create(context, StatusCodes.Status409Conflict, conflict.Code, conflict.Message);
                problem.Extensions["currentStatus"] = conflict.CurrentStatus.ToString();
                problem.Extensions["currentVersion"] = conflict.CurrentVersion;
                return problem;

            case ScreenshotRejectedException rejected:
                return ToProblem(context, rejected);

            case RequestFailedException failed:
                return Problems.Create(context, StatusFor(failed), failed.Code, failed.Message);

            case BadHttpRequestException bad:
                var (badCode, badTitle) = Problems.Describe(bad.StatusCode);
                return Problems.Create(context, bad.StatusCode, badCode, badTitle);

            case StorageUnavailableException or DbException or DbUpdateException { InnerException: DbException }
                or TimeoutException:
                LogDependencyFailed(exception);
                var (downCode, downTitle) = Problems.Describe(StatusCodes.Status503ServiceUnavailable);
                return Problems.Create(context, StatusCodes.Status503ServiceUnavailable, downCode, downTitle);

            default:
                LogUnexpected(exception);
                var (code, title) = Problems.Describe(StatusCodes.Status500InternalServerError);
                return Problems.Create(context, StatusCodes.Status500InternalServerError, code, title);
        }
    }

    private static ProblemDetails ToProblem(HttpContext context, ScreenshotRejectedException rejected)
    {
        var status = rejected.Code switch
        {
            ErrorCodes.ScreenshotTooLarge => StatusCodes.Status413PayloadTooLarge,
            ErrorCodes.ScreenshotTypeUnsupported => StatusCodes.Status415UnsupportedMediaType,
            _ => StatusCodes.Status400BadRequest,
        };
        var problem = Problems.Create(context, status, rejected.Code, rejected.Message);
        problem.Extensions["errors"] = new Dictionary<string, string[]> { ["screenshot"] = [rejected.Message] };
        problem.Extensions["errorCodes"] = new Dictionary<string, string[]> { ["screenshot"] = [rejected.Code] };
        return problem;
    }

    private static int StatusFor(RequestFailedException failed) => failed switch
    {
        NotFoundException => StatusCodes.Status404NotFound,
        SignInFailedException => StatusCodes.Status401Unauthorized,
        ConflictException => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    [LoggerMessage(LogLevel.Error, "A database or storage call failed.")]
    private partial void LogDependencyFailed(Exception exception);

    [LoggerMessage(LogLevel.Error, "An unexpected error occurred.")]
    private partial void LogUnexpected(Exception exception);
}
