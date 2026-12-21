using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Audit;
using Scorecard.Infrastructure.Health;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using StackExchange.Redis;

namespace Scorecard.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres is not configured.");
        var redis = configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings:Redis is not configured.");

        services.AddSingleton(_ => NpgsqlDataSource.Create(postgres));
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redis);
            options.AbortOnConnectFail = false; // start even when Redis is down; health reports it
            options.ConnectTimeout = 2000;
            options.AsyncTimeout = 2000;
            options.SyncTimeout = 2000;
            return ConnectionMultiplexer.Connect(options);
        });

        services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres")
            .AddCheck<RedisHealthCheck>("redis");

        // Organization boundary (spec 0003, ADR-0004): the session's organization; the system scope is per DI scope.
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<TenantSystemScope>();
        services.AddDbContext<ScorecardDbContext>((provider, options) =>
            options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>()));
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<ScorecardDbContext>());

        // Thresholds are configuration (spec 0002, Constraints; B-3); the defaults are the spec's.
        services.AddSingleton(configuration.GetSection("Auth:Throttle").Get<LoginThrottlePolicy>() ?? LoginThrottlePolicy.Default);
        services.AddSingleton(configuration.GetSection("Auth:Session").Get<SessionLifetime>() ?? SessionLifetime.Default);
        var auth = configuration.GetSection(AuthOptions.Section).Get<AuthOptions>() ?? new AuthOptions();
        auth.CreateKey(); // fail fast: no key, no API (plan 0002)
        services.AddSingleton(auth);

        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();
        services.AddScoped<ISessionStore, SessionStore>();
        services.AddScoped<ISecurityEventLog, SecurityEventLog>();
        services.AddSingleton<IAccessEventRecorder, AccessEventRecorder>();
        services.AddSingleton<IPasswordVerifier, PasswordVerifier>();
        services.AddSingleton<ILoginThrottle, RedisLoginThrottle>();
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
        services.AddScoped<DevelopmentSeeder>();

        return services;
    }

    /// <summary>Applies migrations when Database:MigrateOnStartup is true, then seeds Development data.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database.MigrateAsync(cancellationToken);
        }

        await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync(cancellationToken);
    }
}
