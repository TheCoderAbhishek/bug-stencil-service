using System.Diagnostics;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.Mvc;

namespace BugStencil.Api.Errors;

/// <summary>Builds every error response: status, title, code, traceId and, when useful, errors by field.</summary>
internal static class Problems
{
    private const string ContentType = "application/problem+json";

    public static ProblemDetails Create(HttpContext context, int status, string code, string title)
    {
        var problem = new ProblemDetails { Status = status, Title = title };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = TraceId(context);
        return problem;
    }

    public static ProblemDetails CreateInvalid(HttpContext context, IReadOnlyList<FieldError> errors)
    {
        var problem = Create(
            context, StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, "Some answers need attention.");
        var byField = errors.GroupBy(e => e.Field).ToList();
        problem.Extensions["errors"] = byField.ToDictionary(g => g.Key, g => g.Select(e => e.Message).Distinct().ToArray());
        problem.Extensions["errorCodes"] = byField.ToDictionary(g => g.Key, g => g.Select(e => e.Code).Distinct().ToArray());
        return problem;
    }

    public static ObjectResult Result(HttpContext context, int status, string code, string title) =>
        Result(Create(context, status, code, title));

    public static ObjectResult Result(ProblemDetails problem) =>
        new(problem) { StatusCode = problem.Status, ContentTypes = { ContentType } };

    public static Task WriteAsync(HttpContext context, int status, string code, string title) =>
        WriteAsync(context, Create(context, status, code, title));

    public static Task WriteAsync(HttpContext context, ProblemDetails problem)
    {
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return context.Response.WriteAsJsonAsync(
            problem, options: null, contentType: ContentType, cancellationToken: context.RequestAborted);
    }

    /// <summary>The same ID that the request log line carries.</summary>
    public static string TraceId(HttpContext context) =>
        Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

    /// <summary>For responses that ASP.NET Core creates without a body, such as 404 for an unknown route.</summary>
    public static (string Code, string Title) Describe(int status) => status switch
    {
        StatusCodes.Status400BadRequest => (ErrorCodes.MalformedRequest, "The request could not be read."),
        StatusCodes.Status401Unauthorized => (ErrorCodes.AuthenticationRequired, "Sign in to continue."),
        StatusCodes.Status403Forbidden => (ErrorCodes.Forbidden, "You cannot do this."),
        StatusCodes.Status404NotFound => (ErrorCodes.NotFound, "This item does not exist or is not available."),
        StatusCodes.Status405MethodNotAllowed => (ErrorCodes.MethodNotAllowed, "This address does not support that method."),
        StatusCodes.Status413PayloadTooLarge => (ErrorCodes.RequestTooLarge, "The request is larger than allowed."),
        StatusCodes.Status415UnsupportedMediaType =>
            (ErrorCodes.UnsupportedMediaType, "The request uses an unsupported content type."),
        StatusCodes.Status503ServiceUnavailable =>
            (ErrorCodes.DependencyUnavailable, "A service we depend on is not available. Try again in a moment."),
        _ => (ErrorCodes.Unexpected, "Something went wrong. Try again."),
    };
}
