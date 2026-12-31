namespace BugStencil.Application.Abstractions;

public sealed record AccountDto(Guid Id, string Email);

public interface IAccountService
{
    /// <summary>Creates an account, or returns null when the email cannot be used.</summary>
    Task<AccountDto?> RegisterAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Starts a session, or returns null for any failure, including a lockout.</summary>
    Task<AccountDto?> SignInAsync(string email, string password, CancellationToken cancellationToken);

    Task SignOutAsync(CancellationToken cancellationToken);
}
