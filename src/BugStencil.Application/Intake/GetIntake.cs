using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using BugStencil.Domain.Projects;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BugStencil.Application.Intake;

public sealed record IntakeDto(string ProjectName);

public sealed record GetIntake(string? Token) : IRequest<IntakeDto>;

public sealed class GetIntakeHandler(IAppDbContext db) : IRequestHandler<GetIntake, IntakeDto>
{
    public async Task<IntakeDto> Handle(GetIntake request, CancellationToken cancellationToken)
    {
        if (!LinkToken.TryParse(request.Token, out var token))
        {
            throw NotFoundException.Link();
        }

        var hash = token.Hash;
        return await db.Projects.AsNoTracking()
            .Where(p => p.LinkHash == hash)
            .Select(p => new IntakeDto(p.Name))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFoundException.Link();
    }
}
