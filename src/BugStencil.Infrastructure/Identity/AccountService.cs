using BugStencil.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace BugStencil.Infrastructure.Identity;

internal sealed class AccountService(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn)
    : IAccountService
{
    /// <summary>Verified when an email is unknown, so the answer takes about as long as for a real account.</summary>
    private static readonly string UnknownUserHash =
        new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), Guid.NewGuid().ToString());

    public async Task<AccountDto?> RegisterAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser { Id = Guid.CreateVersion7(), UserName = email, Email = email };

        IdentityResult result;
        try
        {
            result = await users.CreateAsync(user, password);
        }
        catch (UniqueConstraintException)
        {
            // Two sign-ups for the same email passed the first check at the same time.
            return null;
        }

        return result.Succeeded ? new AccountDto(user.Id, email) : null;
    }

    public async Task<AccountDto?> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), UnknownUserHash, password);
            return null;
        }

        var result = await signIn.PasswordSignInAsync(user, password, isPersistent: false, lockoutOnFailure: true);
        return result.Succeeded ? new AccountDto(user.Id, user.Email!) : null;
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => signIn.SignOutAsync();
}
