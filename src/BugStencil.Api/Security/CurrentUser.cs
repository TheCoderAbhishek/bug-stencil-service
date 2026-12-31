using System.Security.Claims;
using BugStencil.Application.Abstractions;

namespace BugStencil.Api.Security;

internal sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid Id => Find(accessor.HttpContext?.User)?.Id
        ?? throw new InvalidOperationException("This operation needs a signed-in developer.");

    public static AccountDto? Find(ClaimsPrincipal? principal) =>
        principal?.Identity?.IsAuthenticated == true
        && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        && principal.FindFirstValue(ClaimTypes.Email) is { } email
            ? new AccountDto(id, email)
            : null;
}
