using System.Collections.Concurrent;
using BugStencil.Application.Abstractions;
using BugStencil.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog.Core;
using Serilog.Events;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(BugStencil.Api.Tests.SqlServer))]

namespace BugStencil.Api.Tests;

/// <summary>One real SQL Server with the real migrations, shared by every test. Tests use their own accounts.</summary>
public sealed class SqlServer : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString().Replace("Database=master", "Database=BugStencilTests");
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

/// <summary>The real application in memory, with replaceable storage, clock and database faults.</summary>
public sealed class TestApp(SqlServer sql, Action<IServiceCollection>? configure = null) : WebApplicationFactory<Program>
{
    public const string Origin = "https://bugs.example.test";

    public MemoryScreenshotStore Screenshots { get; } = new();

    public CapturedLogs Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", sql.ConnectionString);
        builder.UseSetting("App:Origin", Origin);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IScreenshotStore>();
            services.AddSingleton<IScreenshotStore>(Screenshots);
            services.AddSingleton<ILogEventSink>(Logs);
            configure?.Invoke(services);
        });
    }

    public ApiClient CreateApiClient() => new(CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    }));

    /// <summary>A client that is already signed in with a new account.</summary>
    public async Task<ApiClient> SignInNewDeveloperAsync()
    {
        var client = CreateApiClient();
        await client.RegisterAndSignInAsync($"dev-{Guid.NewGuid():N}@example.com");
        return client;
    }
}

public sealed class MemoryScreenshotStore : IScreenshotStore
{
    public ConcurrentDictionary<string, byte[]> Objects { get; } = new();

    public Func<Task>? BeforeSave { get; set; }

    public bool FailSaves { get; set; }

    public bool FailDeletes { get; set; }

    public async Task SaveAsync(string objectKey, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        if (BeforeSave is not null)
        {
            await BeforeSave();
        }

        if (FailSaves)
        {
            throw new StorageUnavailableException("Test failure.", new IOException());
        }

        Assert.True(Objects.TryAdd(objectKey, content));
    }

    public Task<byte[]?> ReadAsync(string objectKey, CancellationToken cancellationToken) =>
        Task.FromResult(Objects.GetValueOrDefault(objectKey));

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
    {
        if (FailDeletes)
        {
            throw new StorageUnavailableException("Test failure.", new IOException());
        }

        Objects.TryRemove(objectKey, out _);
        return Task.CompletedTask;
    }
}

public sealed class CapturedLogs : ILogEventSink
{
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);

    /// <summary>Everything a log file could contain: message, properties and exceptions.</summary>
    public string AllText() => string.Join('\n', Events.Select(e =>
        $"{e.Level} {e.RenderMessage()} {string.Join(' ', e.Properties.Select(p => $"{p.Key}={p.Value}"))} {e.Exception}"));
}
