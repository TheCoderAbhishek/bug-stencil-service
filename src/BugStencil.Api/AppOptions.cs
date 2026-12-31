namespace BugStencil.Api;

public sealed class AppOptions
{
    public const string Section = "App";

    /// <summary>The public address of the site, such as https://bugs.example.com. Reporting links start with it.</summary>
    public string Origin { get; set; } = string.Empty;

    public string LinkFor(string token) => $"{Origin.TrimEnd('/')}/r/{token}";

    /// <summary>Requires HTTPS. Development may also use http on this computer, for the web dev server.</summary>
    public bool HasValidOrigin(bool isDevelopment) =>
        Uri.TryCreate(Origin, UriKind.Absolute, out var uri)
        && uri.PathAndQuery == "/"
        && uri.Fragment.Length == 0
        && uri.UserInfo.Length == 0
        && (uri.Scheme == Uri.UriSchemeHttps || (isDevelopment && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));
}
