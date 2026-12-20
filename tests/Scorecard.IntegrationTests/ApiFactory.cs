using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Scorecard.IntegrationTests;

/// <summary>
/// The API against real PostgreSQL 18 and Redis 8 containers, a fresh pair per factory (docs/testing.md,
/// Resource hygiene 5). Containers are disposed explicitly; Ryuk is only the safety net.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>2026-12-20 12:00 Istanbul — a fixed clock (docs/testing.md, Determinism).</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    public PostgreSqlContainer Postgres { get; } = new PostgreSqlBuilder("postgres:18").Build();

    public RedisContainer Redis { get; } = new RedisBuilder("redis:8").Build();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(Postgres.StartAsync(), Redis.StartAsync());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Postgres", Postgres.GetConnectionString() + ";Timeout=2");
        builder.UseSetting("ConnectionStrings:Redis", Redis.GetConnectionString());
        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FakeTimeProvider(Now))));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Postgres.DisposeAsync();
        await Redis.DisposeAsync();
    }
}
