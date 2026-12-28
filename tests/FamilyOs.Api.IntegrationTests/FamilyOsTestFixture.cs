using DotNet.Testcontainers.Builders;
using FamilyOs.Api.IntegrationTests.Fakes;
using FamilyOs.Application.Abstractions.Auth;
using FamilyOs.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace FamilyOs.Api.IntegrationTests;

[CollectionDefinition("IntegrationTests")]
public sealed class IntegrationTestsFixtureGroup : ICollectionFixture<FamilyOsTestFixture> { }

[Trait("Category", "Integration")]
public sealed class FamilyOsTestFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    /// <summary>
    /// Test-only secret for the dev-only /api/v1/auth/test-login endpoint (ADR-0018 hardening).
    /// Must be >=32 chars to satisfy AuthModule's configured-secret length gate. Tests that need
    /// a mismatching value use any other string instead.
    /// </summary>
    public const string TestLoginSecret = "integration-tests-test-login-secret-32chars-min";

    public HttpClient Client { get; private set; } = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        // Run migrations BEFORE building the WebApplicationFactory.
        // The factory's NpgsqlDataSource caches PostgreSQL type metadata (enum OIDs etc.)
        // on first connection. If migrations run after the first connection, the custom
        // enum types (app.user_role, app.relation, …) are not yet in the cache and every
        // enum-column INSERT/SELECT fails with DbType = Object → 500.
        // A plain connection-string DbContext is sufficient for migrations (they use raw SQL).
        await RunMigrationsAsync(_postgres.GetConnectionString());

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Default", _postgres.GetConnectionString());
                builder.UseSetting("ConnectionStrings:MigrationConnection", _postgres.GetConnectionString());
                builder.UseSetting("Auth:GoogleClientId", "test-client-id");
                builder.UseSetting("Auth:BootstrapAdmin", "admin@test.com");
                builder.UseSetting("Auth:AllowedEmails:0", "admin@test.com");
                builder.UseSetting("Auth:AllowedEmails:1", "nonadmin@test.local");
                // Allowlisted but otherwise unused by any other test — reserved for
                // TestLoginHardeningTests.TestLogin_ExistingNonBootstrapAdmin_Returns403, which
                // seeds its own UserAccount directly and must not collide with "nonadmin@test.local"
                // (used by other Auth tests via FakeGoogleTokenValidator's real-login flow).
                builder.UseSetting("Auth:AllowedEmails:2", "rogueadmin@test.local");
                // Dev-only test-login endpoint hardening (ADR-0018): enabled with a valid
                // >=32-char secret by default so most tests exercise the "happy" gate; tests
                // that specifically probe the gate itself override Enabled/Secret/environment.
                builder.UseSetting("Auth:TestLogin:Enabled", "true");
                builder.UseSetting("Auth:TestLogin:Secret", TestLoginSecret);
                // Off by default: many tests share this one fixture/user within the same
                // fixed 1-minute window, so a real limit would make the suite flaky. Tests
                // that specifically exercise rate limiting use CreateClientWithRateLimiting.
                builder.UseSetting("RateLimiting:Enabled", "false");
                // Tool-calling (ADR-0011) is off by default in appsettings; TD1 needs it on to
                // exercise /tool-calls/confirm|reject. Flat keys, not a config section — matches
                // FamilyOs.Application.DependencyInjection.BuildToolCallTokenOptions's reads.
                builder.UseSetting("FEATURE_NL_COMMANDS", "true");
                builder.UseSetting("TOOLCALL_SIGNING_KEY", "test-signing-key-not-for-prod-use-only");

                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IGoogleTokenValidator>();
                    services.AddSingleton<IGoogleTokenValidator, FakeGoogleTokenValidator>();
                });
            });

        Client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            // The auth cookie is CookieSecurePolicy.Always ("__Host-" prefix); the client must
            // use an https base address or CookieContainer silently drops it on every request
            // after login, since TestServer never marks a plain http request as IsHttps.
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>Resolves a scoped service from a fresh DI scope off the running factory — used
    /// to build real signed tool-call proposal tokens directly (IToolCallTokenService) without
    /// going through the LLM-backed planner.</summary>
    public T ResolveService<T>() where T : notnull
        => _factory.Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    /// <summary>
    /// Creates an independent client against the same running Postgres container, with the
    /// hosting environment overridden — used to exercise environment-gated behavior (e.g. the
    /// test-login endpoint's Production-only 404) without spinning up a second container.
    /// </summary>
    public HttpClient CreateClientWithEnvironment(string environment)
    {
        var factory = _factory.WithWebHostBuilder(builder => builder.UseEnvironment(environment));
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>
    /// Creates an independent client (same Postgres container) with Auth:TestLogin:Enabled
    /// forced to false — used to verify the test-login endpoint 404s when the feature is
    /// configured off, even though the environment/secret gates would otherwise pass.
    /// </summary>
    public HttpClient CreateClientWithTestLoginDisabled()
    {
        var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Auth:TestLogin:Enabled", "false"));

        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>
    /// Creates an independent client (same Postgres container) with Auth:TestLogin:Secret
    /// overridden — used to verify the ">= 32 characters" configured-secret gate: a short or
    /// empty secret must make the endpoint 404 even when the caller sends that same value.
    /// </summary>
    public HttpClient CreateClientWithTestLoginSecret(string secret)
    {
        var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Auth:TestLogin:Secret", secret));

        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>
    /// Creates an independent client (same Postgres container) with rate limiting explicitly
    /// enabled and small, test-friendly limits — used only by tests that verify the limiter
    /// itself, so they don't need to fire 100+ real requests to trip it.
    /// </summary>
    public HttpClient CreateClientWithRateLimiting(int globalPermitLimit, int aiPermitLimit)
    {
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Enabled", "true");
            builder.UseSetting("RateLimiting:Global:PermitLimit", globalPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("RateLimiting:Ai:PermitLimit", aiPermitLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        });

        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
        });
    }

    /// <summary>
    /// A client that never auto-manages cookies (WebApplicationFactoryClientOptions.HandleCookies
    /// = false) — lets a test capture a session cookie value and keep sending it manually even
    /// after a later response (e.g. logout) tells a normal client to drop it, so the test can
    /// tell "the server rejects this jti now" apart from "the client stopped sending a cookie".
    /// </summary>
    public HttpClient CreateClientWithoutCookieHandling()
    {
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private static async Task RunMigrationsAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "app");
                npgsql.UseVector();
            })
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new FamilyOsDbContext(options);
        await db.Database.MigrateAsync();
    }
}
