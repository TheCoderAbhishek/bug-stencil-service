namespace BugStencil.Application.Abstractions;

public interface ICurrentUser
{
    /// <summary>The signed-in developer. Throws when nobody is signed in.</summary>
    Guid Id { get; }
}
