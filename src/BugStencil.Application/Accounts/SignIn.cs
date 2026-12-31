using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using FluentValidation;
using MediatR;

namespace BugStencil.Application.Accounts;

public sealed record SignIn(string? Email, string? Password) : IRequest<AccountDto>;

public sealed class SignInValidator : AbstractValidator<SignIn>
{
    public SignInValidator()
    {
        RuleFor(x => x.Email).Must(email => !string.IsNullOrWhiteSpace(email))
            .WithErrorCode(FieldCodes.Required).WithMessage("Email is required.");
        RuleFor(x => x.Password).Must(password => !string.IsNullOrEmpty(password))
            .WithErrorCode(FieldCodes.Required).WithMessage("Password is required.");
    }
}

public sealed class SignInHandler(IAccountService accounts) : IRequestHandler<SignIn, AccountDto>
{
    public async Task<AccountDto> Handle(SignIn request, CancellationToken cancellationToken)
    {
        var email = request.Email!.Trim();
        var password = request.Password!;

        // Values that can never match skip the password hash, which would only cost CPU.
        if (email.Length > AccountRules.EmailMax || password.Length > AccountRules.PasswordMax)
        {
            throw new SignInFailedException();
        }

        return await accounts.SignInAsync(email, password, cancellationToken) ?? throw new SignInFailedException();
    }
}
