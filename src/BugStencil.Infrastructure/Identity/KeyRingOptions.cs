namespace BugStencil.Infrastructure.Identity;

/// <summary>Certificates that protect the Data Protection keys kept in the database.</summary>
public sealed class KeyRingOptions
{
    public const string Section = "Keys";

    /// <summary>A PKCS#12 file (.pfx), or a PEM file (.pem) with the certificate and private key.</summary>
    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }

    /// <summary>Earlier certificates, kept so that older keys can still be read.</summary>
    public string[] PreviousCertificatePaths { get; set; } = [];
}
