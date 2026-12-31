using BugStencil.Application.Abstractions;
using MediatR;

namespace BugStencil.Application.Accounts;

public sealed record SignOut : IRequest;

public sealed class SignOutHandler(IAccountService accounts) : IRequestHandler<SignOut>
{
    public Task Handle(SignOut request, CancellationToken cancellationToken) => accounts.SignOutAsync(cancellationToken);
}
