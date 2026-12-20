using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef` build the model without starting the API (plan 0002, L-1). Migrations are generated
/// offline; the connection string is only a placeholder and is never opened.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ScorecardDbContext>
{
    public ScorecardDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql("Host=design-time;Database=scorecard")
            .Options);
}
