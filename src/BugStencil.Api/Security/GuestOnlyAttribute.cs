using BugStencil.Api.Errors;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BugStencil.Api.Security;

/// <summary>For sign-up and sign-in, which make no sense inside an existing session.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class GuestOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            context.Result = Problems.Result(
                context.HttpContext, StatusCodes.Status409Conflict, ErrorCodes.AlreadySignedIn,
                "You are already signed in. Sign out first.");
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
