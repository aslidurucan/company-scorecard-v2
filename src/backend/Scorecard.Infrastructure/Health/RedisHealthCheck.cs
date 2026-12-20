using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Scorecard.Infrastructure.Health;

/// <summary>Healthy when Redis answers PING (spec 0001, AC-2).</summary>
public sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!redis.IsConnected)
            {
                return HealthCheckResult.Unhealthy("Redis not connected");
            }

            await redis.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Redis unreachable", ex);
        }
    }
}
