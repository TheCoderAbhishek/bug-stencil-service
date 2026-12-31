namespace BugStencil.Domain.Reports;

/// <summary>
/// Cleans the "affected page" value. It is stored as text and never fetched.
/// </summary>
public static class PageUrl
{
    /// <summary>
    /// Accepts an absolute HTTPS URL or a path that starts with one slash, and removes the query and fragment.
    /// A blank value is valid and becomes null.
    /// </summary>
    public static bool TryNormalize(string? input, out string? normalized)
    {
        normalized = null;
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\'))
        {
            return false;
        }

        var end = text.AsSpan().IndexOfAny('?', '#');
        var bare = end < 0 ? text : text[..end];

        var valid = bare.StartsWith('/')
            ? !bare.StartsWith("//", StringComparison.Ordinal)
            : IsSafeHttpsUrl(bare);

        if (!valid || bare.Length > ReportLimits.PageUrlMax)
        {
            return false;
        }

        normalized = bare;
        return true;
    }

    private static bool IsSafeHttpsUrl(string text)
    {
        const string prefix = "https://";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Host.Length == 0)
        {
            return false;
        }

        // Look at the raw text too: "https://@host" has an empty user name that Uri does not report.
        var pathStart = text.IndexOf('/', prefix.Length);
        var authority = pathStart < 0 ? text[prefix.Length..] : text[prefix.Length..pathStart];
        return uri.UserInfo.Length == 0 && !authority.Contains('@');
    }
}
