using System.Security.Cryptography.X509Certificates;
using BugStencil.Application.Abstractions;
using BugStencil.Application.Accounts;
using BugStencil.Infrastructure.Identity;
using BugStencil.Infrastructure.Imaging;
using BugStencil.Infrastructure.Persistence;
using BugStencil.Infrastructure.Storage;
using Google.Cloud.Storage.V1;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace BugStencil.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<AppDbContext>((provider, options) => options.UseSqlServer(
            provider.GetRequiredService<IConfiguration>().GetConnectionString("Default")
            ?? throw new InvalidOperationException("Set ConnectionStrings:Default.")));
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());

        services.AddAccounts();
        services.AddKeyRing(configuration, environment);
        services.AddScreenshots(environment);
        return services;
    }

    private static void AddAccounts(this IServiceCollection services)
    {
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                // The PRD sets a length rule only. The application validator reports it to the client.
                options.Password.RequiredLength = AccountRules.PasswordMin;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.User.RequireUniqueEmail = true;

                // The user name is the email, which may use characters outside Identity's default list.
                options.User.AllowedUserNameCharacters = string.Empty;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager();
        services.AddScoped<IAccountService, AccountService>();
    }

    private static void AddKeyRing(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var keys = services.AddDataProtection()
            .SetApplicationName("BugStencil")
            .PersistKeysToDbContext<AppDbContext>();

        var options = configuration.GetSection(KeyRingOptions.Section).Get<KeyRingOptions>() ?? new KeyRingOptions();
        if (!string.IsNullOrWhiteSpace(options.CertificatePath))
        {
            keys.ProtectKeysWithCertificate(LoadCertificate(options.CertificatePath, options.CertificatePassword));
            keys.UnprotectKeysWithAnyCertificate(
                [.. options.PreviousCertificatePaths.Select(path => LoadCertificate(path, options.CertificatePassword))]);
        }
        else if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Set Keys:CertificatePath. Session keys must be encrypted outside development.");
        }
    }

    private static X509Certificate2 LoadCertificate(string path, string? password) =>
        Path.GetExtension(path).Equals(".pem", StringComparison.OrdinalIgnoreCase)
            ? X509Certificate2.CreateFromPemFile(path)
            : X509CertificateLoader.LoadPkcs12FromFile(path, password);

    private static void AddScreenshots(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.Section)
            .Validate(o => o.HasOneTarget, "Set either Storage:Bucket or Storage:LocalPath.")
            .Validate(
                o => environment.IsDevelopment() || string.IsNullOrWhiteSpace(o.LocalPath),
                "Storage:LocalPath is for development only. Set Storage:Bucket.")
            .ValidateOnStart();

        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<IScreenshotStore>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<StorageOptions>>().Value;
            return string.IsNullOrWhiteSpace(options.Bucket)
                ? new LocalScreenshotStore(options.LocalPath!)
                : new CloudScreenshotStore(new Lazy<StorageClient>(() => StorageClient.Create()), options.Bucket);
        });
    }
}
