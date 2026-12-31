namespace BugStencil.Application.Errors;

/// <summary>Stable codes in error responses. The web app translates these, so never rename one.</summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string MalformedRequest = "malformed_request";
    public const string RequestTooLarge = "request_too_large";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string ScreenshotTooLarge = "screenshot_too_large";
    public const string ScreenshotTypeUnsupported = "screenshot_type_unsupported";
    public const string ScreenshotUnreadable = "screenshot_unreadable";
    public const string ScreenshotDimensionsTooLarge = "screenshot_dimensions_too_large";
    public const string AuthenticationRequired = "authentication_required";
    public const string InvalidCredentials = "invalid_credentials";
    public const string AlreadySignedIn = "already_signed_in";
    public const string CsrfInvalid = "csrf_invalid";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string LinkUnavailable = "link_unavailable";
    public const string RegistrationUnavailable = "registration_unavailable";
    public const string StaleVersion = "stale_version";
    public const string InvalidTransition = "invalid_transition";
    public const string RateLimited = "rate_limited";
    public const string DependencyUnavailable = "dependency_unavailable";
    public const string Unexpected = "unexpected_error";
}

/// <summary>Stable codes for one invalid field.</summary>
public static class FieldCodes
{
    public const string Required = "required";
    public const string Length = "length";
    public const string Count = "count";
    public const string Range = "range";
    public const string NotAllowed = "not_allowed";
    public const string InvalidFormat = "invalid_format";
}
