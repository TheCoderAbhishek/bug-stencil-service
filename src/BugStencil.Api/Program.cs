using System.Text.Json.Serialization;
using BugStencil.Api;
using BugStencil.Api.Documentation;
using BugStencil.Api.Errors;
using BugStencil.Api.Logging;
using BugStencil.Api.Security;
using BugStencil.Application;
using BugStencil.Application.Abstractions;
using BugStencil.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

// Hosted containers receive their port in PORT and must listen on every interface.
if (builder.Configuration["PORT"] is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = RequestLimits.IntakeBytes;
});

builder.AddAppLogging();

var isDevelopment = builder.Environment.IsDevelopment();
builder.Services.AddOptions<AppOptions>().BindConfiguration(AppOptions.Section)
    .Validate(o => o.HasValidOrigin(isDevelopment), "Set App:Origin to the site's https address, without a path.")
    .ValidateOnStart();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddAuthorization();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "__Host-bugstencil-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;

    // This is an API: answer with JSON and never redirect to a page.
    options.Events.OnRedirectToLogin = context => WriteStatusAsync(context.HttpContext, StatusCodes.Status401Unauthorized);
    options.Events.OnRedirectToAccessDenied = context => WriteStatusAsync(context.HttpContext, StatusCodes.Status403Forbidden);
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = RequireCsrfTokenFilter.HeaderName;
    options.SuppressXFrameOptionsHeader = true;
    options.Cookie.Name = "__Host-bugstencil-csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
});

builder.Services.AddControllers(options =>
    {
        options.Filters.Add<RequireCsrfTokenFilter>();
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = ModelStateErrors.ToResult;
        options.SuppressMapClientErrors = true;
    })
    .AddJsonOptions(options =>
    {
        // Strict: the text "412" is not accepted where a number is expected.
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    });

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});

builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddRateLimiter(IntakeRateLimit.Configure);
builder.Services.AddHealthChecks();

var docsEnabled = builder.Configuration.GetValue<bool>(ApiDocs.EnabledSetting);
if (docsEnabled)
{
    builder.Services.AddApiDocs();
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    // The hosting proxy ends HTTPS and reports the original scheme. Its address is not known in advance.
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

if (!isDevelopment)
{
    app.UseForwardedHeaders();
    app.UseHsts();
}

app.UseSecurityHeaders();
app.UseRequestLog();
app.UseExceptionHandler(_ => { });
app.UseStatusCodePages(context => WriteStatusAsync(context.HttpContext, context.HttpContext.Response.StatusCode));

// The compiled web app, when it is present, is served from the same origin.
var hasWebApp = app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists;
if (hasWebApp)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

if (docsEnabled)
{
    app.MapApiDocs();
}

if (hasWebApp)
{
    // Unknown API addresses must answer with a JSON error, never with the web app's page.
    app.MapFallbackToFile("{*path:regex(^(?!api(/|$)))}", "index.html");
}
else if (docsEnabled)
{
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
}

await app.RunAsync();

static Task WriteStatusAsync(HttpContext context, int status)
{
    var (code, title) = Problems.Describe(status);
    return Problems.WriteAsync(context, status, code, title);
}

/// <summary>Lets the test projects start the application.</summary>
public partial class Program;
