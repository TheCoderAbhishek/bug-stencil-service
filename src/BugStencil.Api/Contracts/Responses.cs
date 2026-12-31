using BugStencil.Application.Abstractions;

namespace BugStencil.Api.Contracts;

/// <param name="User">The signed-in developer, or null.</param>
/// <param name="CsrfToken">Send this in the X-CSRF-TOKEN header of every POST, PATCH and DELETE request.</param>
public sealed record SessionResponse(AccountDto? User, string CsrfToken);

/// <param name="Url">The full reporting link. It is shown only once and cannot be read again.</param>
public sealed record LinkResponse(string Url);
