using BugStencil.Api.Contracts;
using BugStencil.Api.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BugStencil.Api.Controllers;

[ApiController]
[Route("api/session")]
[Tags("Session")]
[AllowAnonymous]
public sealed class SessionController(IAntiforgery antiforgery) : ControllerBase
{
    /// <summary>Get the current session</summary>
    /// <remarks>
    /// Returns the signed-in developer, or null, and a security token. Call this before the first write, and again
    /// after signing in or out, because the token belongs to the current user.
    /// </remarks>
    [HttpGet(Name = "GetSession")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public ActionResult<SessionResponse> Get()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return new SessionResponse(CurrentUser.Find(User), tokens.RequestToken!);
    }
}
