using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace BugStencil.Domain.Projects;

/// <summary>
/// The secret in a reporting link: 32 random bytes as base64url. Only <see cref="Hash"/> is ever stored.
/// </summary>
public sealed class LinkToken
{
    public const int ByteLength = 32;
    public const int TextLength = 43;

    private LinkToken(string value, byte[] hash)
    {
        Value = value;
        Hash = hash;
    }

    /// <summary>The raw token. Return it once, and never store or log it.</summary>
    public string Value { get; }

    public byte[] Hash { get; }

    public static LinkToken Generate() => FromBytes(RandomNumberGenerator.GetBytes(ByteLength));

    public static bool TryParse(string? text, [NotNullWhen(true)] out LinkToken? token)
    {
        token = null;
        if (text is not { Length: TextLength } || !Base64Url.IsValid(text))
        {
            return false;
        }

        var bytes = Base64Url.DecodeFromChars(text);
        var parsed = FromBytes(bytes);

        // The last character carries unused bits. Accept only the one spelling that was issued.
        if (bytes.Length != ByteLength || parsed.Value != text)
        {
            return false;
        }

        token = parsed;
        return true;
    }

    /// <summary>Hides the secret if a token is ever formatted by mistake.</summary>
    public override string ToString() => "LinkToken(hidden)";

    private static LinkToken FromBytes(byte[] bytes) =>
        new(Base64Url.EncodeToString(bytes), SHA256.HashData(bytes));
}
