using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Scorecard.Infrastructure.Health;

/// <summary>Healthy when PostgreSQL answers <c>SELECT 1</c> within two seconds (spec 0001, AC-2).</summary>
public sealed class PostgresHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(Timeout);
        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cts.Token);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The reason stays in the server log; the response says only Unhealthy (no internals leak).
            return HealthCheckResult.Unhealthy("PostgreSQL unreachable", ex);
        }
    }
}
