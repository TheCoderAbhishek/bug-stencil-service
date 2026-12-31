using BugStencil.Api.Contracts;
using BugStencil.Api.Security;
using BugStencil.Application.Abstractions;
using BugStencil.Application.Accounts;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BugStencil.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Tags("Accounts")]
[RequestSizeLimit(RequestLimits.JsonBytes)]
public sealed class AuthController(ISender sender) : ControllerBase
{
    /// <summary>Create an account</summary>
    /// <remarks>Does not sign in. Continue with the sign-in route.</remarks>
    [HttpPost("register", Name = "Register")]
    [AllowAnonymous, GuestOnly]
    [ProducesResponseType<AccountDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AccountDto>> Register(CredentialsRequest request, CancellationToken cancellationToken) =>
        StatusCode(
            StatusCodes.Status201Created,
            await sender.Send(new RegisterAccount(request.Email, request.Password), cancellationToken));

    /// <summary>Sign in</summary>
    /// <remarks>
    /// Starts an eight-hour session. Five failed attempts lock the account for 15 minutes. Every failure looks the
    /// same. Get a new session token afterwards.
    /// </remarks>
    [HttpPost("login", Name = "Login")]
    [AllowAnonymous, GuestOnly]
    [ProducesResponseType<AccountDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AccountDto>> Login(CredentialsRequest request, CancellationToken cancellationToken) =>
        await sender.Send(new SignIn(request.Email, request.Password), cancellationToken);

    /// <summary>Sign out</summary>
    [HttpPost("logout", Name = "Logout")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await sender.Send(new SignOut(), cancellationToken);
        return NoContent();
    }
}
