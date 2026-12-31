using BugStencil.Api.Errors;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BugStencil.Api.Security;

/// <summary>
/// Reads the form before model binding. Model binding would report a request that is too large as a plain 400.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ReadFormFirstAttribute : Attribute, IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (http.Request.ContentLength > RequestLimits.IntakeBytes)
        {
            context.Result = TooLarge(http);
            return;
        }

        if (http.Request.HasFormContentType)
        {
            try
            {
                await http.Request.ReadFormAsync(http.RequestAborted);
            }
            catch (InvalidDataException exception)
            {
                context.Result = exception.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase)
                    ? TooLarge(http)
                    : Unreadable(http);
                return;
            }
            catch (IOException exception) when (exception is not BadHttpRequestException)
            {
                context.Result = Unreadable(http);
                return;
            }
        }

        await next();
    }

    private static Microsoft.AspNetCore.Mvc.ObjectResult TooLarge(HttpContext http) => Problems.Result(
        http, StatusCodes.Status413PayloadTooLarge, ErrorCodes.RequestTooLarge, "The request is larger than 6 MiB.");

    private static Microsoft.AspNetCore.Mvc.ObjectResult Unreadable(HttpContext http) => Problems.Result(
        http, StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The form could not be read.");
}
