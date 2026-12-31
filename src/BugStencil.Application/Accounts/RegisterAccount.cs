using System.Net.Mail;
using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using FluentValidation;
using MediatR;

namespace BugStencil.Application.Accounts;

public sealed record RegisterAccount(string? Email, string? Password) : IRequest<AccountDto>;

public static class AccountRules
{
    public const int EmailMax = 256;
    public const int PasswordMin = 12;
    public const int PasswordMax = 128;

    public static bool IsEmail(string? text)
    {
        var email = text?.Trim();
        return email is { Length: > 0 and <= EmailMax }
            && !email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            && MailAddress.TryCreate(email, out var address)
            && address.Address == email;
    }
}

public sealed class RegisterAccountValidator : AbstractValidator<RegisterAccount>
{
    public RegisterAccountValidator()
    {
        RuleFor(x => x.Email).Cascade(CascadeMode.Stop)
            .Must(email => !string.IsNullOrWhiteSpace(email))
            .WithErrorCode(FieldCodes.Required).WithMessage("Email is required.")
            .Must(AccountRules.IsEmail)
            .WithErrorCode(FieldCodes.InvalidFormat).WithMessage("Enter a valid email address.");

        // A password is used exactly as typed, so spaces count and nothing is trimmed.
        RuleFor(x => x.Password).Cascade(CascadeMode.Stop)
            .Must(password => !string.IsNullOrEmpty(password))
            .WithErrorCode(FieldCodes.Required).WithMessage("Password is required.")
            .Must(password => password!.Length is >= AccountRules.PasswordMin and <= AccountRules.PasswordMax)
            .WithErrorCode(FieldCodes.Length)
            .WithMessage($"Password must have {AccountRules.PasswordMin} to {AccountRules.PasswordMax} characters.");
    }
}

public sealed class RegisterAccountHandler(IAccountService accounts) : IRequestHandler<RegisterAccount, AccountDto>
{
    public async Task<AccountDto> Handle(RegisterAccount request, CancellationToken cancellationToken) =>
        await accounts.RegisterAsync(request.Email!.Trim(), request.Password!, cancellationToken)
        ?? throw new ConflictException(
            ErrorCodes.RegistrationUnavailable, "This account could not be created. Try signing in instead.");
}
