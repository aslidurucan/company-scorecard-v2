namespace Scorecard.Infrastructure.Identity;

/// <summary>
/// Lets one DI scope write business records with no organization context: the development seeder (ADR-0004), and accepting
/// an invitation or opening an organization (ADR-0005), using a password link or making an only owner's (ADR-0007). Scoped: open in one request or scope, it relaxes nothing anywhere else (plan 0003, L-3).
/// It relaxes only the SaveChanges guard; query filters stay on. <see cref="Begin"/> is called only in
/// Tenancy &amp; Identity (architecture test).
/// </summary>
public sealed class TenantSystemScope
{
    private int depth;

    public bool IsActive => depth > 0;

    public IDisposable Begin()
    {
        depth++;
        return new Closer(this);
    }

    private sealed class Closer(TenantSystemScope scope) : IDisposable
    {
        private bool closed;

        public void Dispose()
        {
            if (!closed)
            {
                closed = true;
                scope.depth--;
            }
        }
    }
}
