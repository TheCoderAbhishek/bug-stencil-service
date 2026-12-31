using System.Data;
using BugStencil.Domain.Projects;
using BugStencil.Domain.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BugStencil.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Project> Projects { get; }

    DbSet<BugReport> Reports { get; }

    /// <summary>Saves changes. Throws <see cref="UniqueConstraintException"/> when a unique index rejects a row.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    Task<IDbContextTransaction> BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken);
}

/// <summary>A unique index rejected the change, usually because another request won a race.</summary>
public sealed class UniqueConstraintException(Exception inner) : Exception("A unique constraint was violated.", inner);
