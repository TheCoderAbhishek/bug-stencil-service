using BugStencil.Api.Errors;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BugStencil.Api.Security;

/// <summary>Requires a valid X-CSRF-TOKEN header on every unsafe request, including the anonymous form.</summary>
internal sealed class RequireCsrfTokenFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public const string HeaderName = "X-CSRF-TOKEN";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
        {
            return;
        }

        // Check for the header first. Without it, the framework would read the whole form to look for a field.
        if (string.IsNullOrEmpty(request.Headers[HeaderName])
            || !await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            context.Result = Problems.Result(
                context.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.CsrfInvalid,
                "The security token is missing or expired. Refresh the session and try again.");
        }
    }
}
