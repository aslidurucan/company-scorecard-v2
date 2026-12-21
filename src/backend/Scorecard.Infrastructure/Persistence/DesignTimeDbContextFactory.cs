using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef` build the model without starting the API (plan 0002, L-1). Migrations are generated
/// offline; the connection string is only a placeholder and is never opened. There is no organization
/// context: the model is built, no business record is read or written (plan 0003, L-1).
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ScorecardDbContext>
{
    public ScorecardDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql("Host=design-time;Database=scorecard")
            .Options, new NoTenantContext(), new TenantSystemScope());
}
