namespace BugStencil.Infrastructure.Storage;

/// <summary>Set exactly one: a private bucket for hosted use, or a folder for local development.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    public string? Bucket { get; set; }

    public string? LocalPath { get; set; }

    public bool HasOneTarget => string.IsNullOrWhiteSpace(Bucket) != string.IsNullOrWhiteSpace(LocalPath);
}
