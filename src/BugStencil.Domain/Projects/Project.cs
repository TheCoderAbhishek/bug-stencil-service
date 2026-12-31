namespace BugStencil.Domain.Projects;

/// <summary>A client project that belongs to one developer and can have one active reporting link.</summary>
public sealed class Project
{
    public const int NameMaxLength = 100;

    private Project()
    {
    }

    public Guid Id { get; private set; }

    public Guid OwnerId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the active link token. Null means reporting is disabled.</summary>
    public byte[]? LinkHash { get; private set; }

    public DateTime CreatedUtc { get; private set; }

    public bool LinkEnabled => LinkHash is not null;

    public static Project Create(Guid ownerId, string name, DateTime createdUtc) => new()
    {
        Id = Guid.CreateVersion7(),
        OwnerId = ownerId,
        Name = RequireName(name),
        CreatedUtc = createdUtc,
    };

    public void Rename(string name) => Name = RequireName(name);

    /// <summary>Activates a link. Any earlier link stops working because its hash is replaced.</summary>
    public void UseLink(LinkToken token) => LinkHash = token.Hash;

    public void DisableLink() => LinkHash = null;

    private static string RequireName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length is > 0 and <= NameMaxLength
            ? trimmed
            : throw new ArgumentException($"A project name has 1 to {NameMaxLength} characters.", nameof(name));
    }
}
