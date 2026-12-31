using Microsoft.AspNetCore.Identity;

namespace BugStencil.Infrastructure.Identity;

/// <summary>A developer account. The email is also the user name.</summary>
public sealed class ApplicationUser : IdentityUser<Guid>;
