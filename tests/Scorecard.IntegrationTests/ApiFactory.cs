using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Scorecard.Api.Auth;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using StackExchange.Redis;
using Role = Scorecard.Domain.Identity.Role;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Scorecard.IntegrationTests;

/// <summary>
/// The API against real PostgreSQL 18 and Redis 8 containers, a fresh pair per factory (docs/testing.md,
/// Resource hygiene 5). Containers are disposed explicitly; Ryuk is only the safety net.
/// Spec 0002 (plan, Testler): one factory per test class; <see cref="ResetAsync"/> before each test empties
/// Redis and puts the clock back to <see cref="Now"/>. event_log is never cleaned (it cannot be): tests filter
/// by their own user or IP. The client IP is set per request with <see cref="TestClientIpHeader"/>.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>2026-12-20 12:00 Istanbul — a fixed clock (docs/testing.md, Determinism).</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Test-only values, not secrets: they exist only inside these throwaway containers.</summary>
    public const string SeedPassword = "integration-seed-password";
    public const string SigningKey = "integration-test-signing-key-0123456789abcdef";
    public const string TrustedProxyNetwork = "10.213.0.0/24";

    /// <summary>Sets the connection's remote address before any middleware runs (tests only).</summary>
    public const string TestClientIpHeader = "X-Test-Remote-Ip";

    public const string DefaultClientIp = "203.0.113.10";

    public PostgreSqlContainer Postgres { get; } = new PostgreSqlBuilder("postgres:18").Build();

    public RedisContainer Redis { get; } = new RedisBuilder("redis:8").Build();

    public string EnvironmentName { get; init; } = "Development";

    /// <summary>true: the API keeps its own 2 s Redis limits; for tests that stop Redis. Otherwise a slow container may take 15 s.</summary>
    public bool ProductRedisLimits { get; init; }

    /// <summary>Seed:Password; null leaves it unset.</summary>
    public string? SeedPasswordSetting { get; init; } = SeedPassword;

    public TestClock Clock { get; } = new(Now);

    public CapturedLogs Logs { get; } = new();

    public CountingPasswordVerifier PasswordVerifier => Services.GetRequiredService<CountingPasswordVerifier>();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(Postgres.StartAsync(), Redis.StartAsync());
    }

    /// <summary>Before each test: empty Redis, no invitations, password links, jobs, quotes or customers, clock back to <see cref="Now"/>.</summary>
    public async Task ResetAsync()
    {
        _ = Server; // the API is up and seeded
        await using var admin = await ConnectionMultiplexer.ConnectAsync(Redis.GetConnectionString() + ",allowAdmin=true");
        await admin.GetServers()[0].FlushDatabaseAsync();
        await ClearQuotesAsync();
        Clock.Reset(Now);
    }

    /// <summary>
    /// Revisions cannot be deleted (BR-3 trigger), so triggers are off for this one connection only (plan 0004, A-4);
    /// unpooled: the setting ends with it. The application has no such way.
    /// </summary>
    private async Task ClearQuotesAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(PostgresConnectionString + ";Pooling=false");
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SET session_replication_role = replica; DELETE FROM invitations; DELETE FROM password_resets; DELETE FROM revenue_lines; DELETE FROM jobs; DELETE FROM quote_revisions; DELETE FROM quotes; DELETE FROM customers;", connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Runs SQL around the application (test set-up and trigger tests).</summary>
    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new Npgsql.NpgsqlConnection(PostgresConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>One more Boreas user, signing in with the seed password; the same one when called again.</summary>
    public async Task<Guid> AddUserAsync(string email, string name, Role role)
    {
        await ExecuteAsync(
            "INSERT INTO users (id, organization_id, email, display_name, role, password_hash) "
            + "SELECT gen_random_uuid(), organization_id, @email, @name, @role, password_hash FROM users WHERE email = 'sahip@boreas.test' "
            + "ON CONFLICT (email) DO NOTHING",
            ("email", email), ("name", name), ("role", role.Code()));
        return await UserIdAsync(email);
    }

    /// <summary>A client of one "browser": cookies are handled by the test, the remote IP is <paramref name="ip"/>.</summary>
    public HttpClient CreateApiClient(string ip = DefaultClientIp)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });
        client.DefaultRequestHeaders.Add(TestClientIpHeader, ip);
        return client;
    }

    public string PostgresConnectionString => Postgres.GetConnectionString();

    /// <summary>One value straight from the database, around the application (spec 0003 tests).</summary>
    public async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = new Npgsql.NpgsqlConnection(PostgresConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    public Task<Guid> UserIdAsync(string email) => ScalarAsync<Guid>("SELECT id FROM users WHERE email = @e", ("e", email));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        builder.UseSetting("ConnectionStrings:Postgres", Postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", Redis.GetConnectionString());
        builder.UseSetting("Auth:SigningKey", SigningKey);
        builder.UseSetting("Network:TrustedProxyNetwork", TrustedProxyNetwork);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        if (SeedPasswordSetting is not null)
        {
            builder.UseSetting("Seed:Password", SeedPasswordSetting);
        }

        builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Debug).AddProvider(Logs));
        builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
            if (!ProductRedisLimits)
            {
                services.Replace(ServiceDescriptor.Singleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(
                    Redis.GetConnectionString() + ",abortConnect=false,connectTimeout=15000,syncTimeout=15000,asyncTimeout=15000")));
            }

            services.AddSingleton(provider => new CountingPasswordVerifier(new Scorecard.Infrastructure.Identity.PasswordVerifier()));
            services.Replace(ServiceDescriptor.Singleton<IPasswordVerifier>(provider => provider.GetRequiredService<CountingPasswordVerifier>()));
            services.AddSingleton<IStartupFilter, TestPipeline>();

            // Spec 0003 (plan, L-4): a test principal only in scopes the test opens; requests keep the JWT path.
            services.AddScoped<TestPrincipalHolder>();
            services.Replace(ServiceDescriptor.Scoped<ICurrentPrincipal>(provider => new ScopedTestPrincipal(
                provider.GetRequiredService<TestPrincipalHolder>(),
                new HttpCurrentPrincipal(provider.GetRequiredService<IHttpContextAccessor>()))));
        });
    }

    /// <summary>A DI scope of the API acting as <paramref name="principal"/>; null: a scope with no session at all.</summary>
    public AsyncServiceScope CreateScopeAs(ICurrentPrincipal? principal)
    {
        var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TestPrincipalHolder>().Principal = principal;
        return scope;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Postgres.DisposeAsync();
        await Redis.DisposeAsync();
    }

    /// <summary>Test-only pipeline pieces: the remote IP first; a throwing route last (DevelopmentErrorTests).</summary>
    private sealed class TestPipeline : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(TestClientIpHeader, out var ip) && IPAddress.TryParse(ip, out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }

                await nextMiddleware(context);
            });
            next(app);
            app.Map("/__test/throw", branch => branch.Run(_ =>
                throw new InvalidOperationException("internal-detail Npgsql.PostgresException at Scorecard.Secret.Type")));
        };
    }
}

/// <summary>Set only by <see cref="ApiFactory.CreateScopeAs"/>; an HTTP request's scope never sets it.</summary>
public sealed class TestPrincipalHolder
{
    public ICurrentPrincipal? Principal { get; set; }
}

/// <summary>The test's principal where one was set, otherwise the request's verified token.</summary>
public sealed class ScopedTestPrincipal(TestPrincipalHolder holder, HttpCurrentPrincipal http) : ICurrentPrincipal
{
    private ICurrentPrincipal Current => holder.Principal ?? http;

    public Guid UserId => Current.UserId;

    public Guid OrganizationId => Current.OrganizationId;

    public Role Role => Current.Role;

    public Guid SessionId => Current.SessionId;
}

public sealed record TestPrincipal(Guid UserId, Guid OrganizationId, Role Role) : ICurrentPrincipal
{
    public Guid SessionId { get; } = Guid.NewGuid();
}

/// <summary>One TimeProvider for the app's lifetime whose time each test resets and advances.</summary>
public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private FakeTimeProvider inner = new(start);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => inner.TimestampFrequency;

    public void Reset(DateTimeOffset start) => inner = new FakeTimeProvider(start);

    public void Advance(TimeSpan delta) => inner.Advance(delta);

    public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

    public override long GetTimestamp() => inner.GetTimestamp();
}

/// <summary>Counts verifications: proves an unknown e-mail still verifies a hash (AC-2).</summary>
public sealed class CountingPasswordVerifier(IPasswordVerifier inner) : IPasswordVerifier
{
    private int calls;

    public int Calls => Volatile.Read(ref calls);

    /// <summary>
    /// A test's hold on verifications (review round 2): runs before each one with the password, so a test decides
    /// which attempts are still being checked and when they finish. Tests set it and clear it in finally.
    /// </summary>
    public Action<string>? BeforeVerify { get; set; }

    public bool Verify(User? user, string password)
    {
        Interlocked.Increment(ref calls);
        BeforeVerify?.Invoke(password);
        return inner.Verify(user, password);
    }
}

/// <summary>Every log line the app writes, with exceptions (AC-12 scans it).</summary>
public sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> lines = new();

    public IReadOnlyCollection<string> Lines => lines;

    public string All => string.Join('\n', lines);

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, lines);

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue($"{logLevel} {category}: {formatter(state, exception)} {exception}");
    }
}

/// <summary>The auth API as a browser calls it; the test holds the refresh cookie itself.</summary>
public static class AuthApi
{
    public const string RefreshCookie = "__Host-scorecard-refresh";

    public sealed record Profile(string Name, string Role, string OrganizationName, IReadOnlyList<string> Permissions);

    public sealed record SignedIn(string AccessToken, DateTimeOffset ExpiresAt, Profile Profile);

    public sealed record Problem(string Type, string Title, int Status);

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, string? email, string? password, string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new { email, password }),
        };
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static Task<HttpResponseMessage> RefreshAsync(this HttpClient client, string? refreshToken, bool csrfHeader = true) =>
        client.SendAsync(WithCookie(HttpMethod.Post, "/api/auth/refresh", refreshToken, csrfHeader), TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> LogoutAsync(this HttpClient client, string? refreshToken, bool csrfHeader = true) =>
        client.SendAsync(WithCookie(HttpMethod.Post, "/api/auth/logout", refreshToken, csrfHeader), TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> GetScorecardAsync(this HttpClient client, string? accessToken) =>
        client.GetAsync("/api/scorecard", accessToken);

    /// <summary>Ayarlar → Kullanıcılar (spec 0003).</summary>
    public static Task<HttpResponseMessage> GetUsersAsync(this HttpClient client, string? accessToken) =>
        client.GetAsync("/api/users", accessToken);

    public static Task<HttpResponseMessage> GetUserAsync(this HttpClient client, string? accessToken, string id) =>
        client.GetAsync("/api/users/" + Uri.EscapeDataString(id), accessToken);

    /// <summary>A GET with the access token, as the client sends it.</summary>
    public static Task<HttpResponseMessage> GetAsync(this HttpClient client, string path, string? accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>The refresh cookie's Set-Cookie line, or null.</summary>
    public static string? RefreshSetCookie(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(value => value.StartsWith(RefreshCookie + "=", StringComparison.Ordinal))
            : null;

    /// <summary>The refresh token value from Set-Cookie, or null.</summary>
    public static string? RefreshToken(this HttpResponseMessage response)
    {
        var line = response.RefreshSetCookie();
        if (line is null)
        {
            return null;
        }

        var value = line[(RefreshCookie.Length + 1)..].Split(';')[0];
        return value.Length == 0 ? null : value;
    }

    public static async Task<SignedIn> SignedInAsync(this HttpResponseMessage response) =>
        (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<SignedIn>(response.Content, TestContext.Current.CancellationToken))!;

    public static async Task<Problem> ProblemAsync(this HttpResponseMessage response) =>
        (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<Problem>(response.Content, TestContext.Current.CancellationToken))!;

    /// <summary>Signs in a seeded user; returns the access and refresh tokens.</summary>
    public static async Task<(string AccessToken, string RefreshToken, SignedIn Body)> SignInAsync(this HttpClient client, string email)
    {
        using var response = await client.LoginAsync(email, ApiFactory.SeedPassword);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"Sign-in of {email} failed: {(int)response.StatusCode}");
        }

        var body = await response.SignedInAsync();
        return (body.AccessToken, response.RefreshToken()!, body);
    }

    private static HttpRequestMessage WithCookie(HttpMethod method, string path, string? refreshToken, bool csrfHeader)
    {
        var request = new HttpRequestMessage(method, path);
        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshCookie}={refreshToken}");
        }

        if (csrfHeader)
        {
            request.Headers.Add("X-Requested-With", "scorecard");
        }

        return request;
    }
}
