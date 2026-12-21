using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Audit;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// The single database (ADR-0001). Spec 0002 adds Tenancy &amp; Identity's tables and the append-only
/// event_log (BR-21: a trigger rejects UPDATE, DELETE and TRUNCATE, see the InitialIdentity migration).
/// Names are snake_case, given explicitly (no naming-convention package, plan 0002 I-1).
/// Spec 0003 (ADR-0004): every <see cref="ITenantOwned"/> entity is filtered to the session's organization on
/// every query, its OrganizationId is a concurrency token, and SaveChanges refuses a write outside it.
/// </summary>
public sealed class ScorecardDbContext(
    DbContextOptions<ScorecardDbContext> options,
    ITenantContext tenant,
    TenantSystemScope systemScope) : DbContext(options), IUnitOfWork
{
    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<RefreshTokenRow> RefreshTokens => Set<RefreshTokenRow>();

    public DbSet<EventLogRow> EventLog => Set<EventLogRow>();

    /// <summary>Read by the query filters on every query (a parameter, not a constant): no context → it throws.</summary>
    internal Guid CurrentOrganizationId => tenant.OrganizationId;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardTenantWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardTenantWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await work(cancellationToken);
        await SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Organization>(entity =>
        {
            entity.ToTable("organizations");
            entity.HasKey(o => o.Id);
            entity.Property(o => o.Id).HasColumnName("id");
            entity.Property(o => o.Name).HasColumnName("name").IsRequired();
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Id).HasColumnName("id");
            entity.Property(u => u.OrganizationId).HasColumnName("organization_id");
            entity.Property(u => u.Email).HasColumnName("email").IsRequired();
            entity.HasIndex(u => u.Email).IsUnique().HasDatabaseName("ux_users_email");
            entity.Property(u => u.DisplayName).HasColumnName("display_name").IsRequired();
            entity.Property(u => u.Role).HasColumnName("role").IsRequired()
                .HasConversion(role => role.Code(), code => ParseRole(code));
            entity.Property(u => u.PasswordHash).HasColumnName("password_hash").IsRequired();
            entity.HasOne<Organization>().WithMany().HasForeignKey(u => u.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Session>(entity =>
        {
            entity.ToTable("sessions");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Id).HasColumnName("id");
            entity.Property(s => s.UserId).HasColumnName("user_id");
            entity.Property(s => s.OrganizationId).HasColumnName("organization_id");
            entity.Property(s => s.CreatedAt).HasColumnName("created_at");
            entity.Property(s => s.LastUsedAt).HasColumnName("last_used_at");
            entity.Property(s => s.RevokedAt).HasColumnName("revoked_at");
            entity.Property(s => s.RevokeReason).HasColumnName("revoke_reason").HasConversion<string>();
            entity.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RefreshTokenRow>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id");
            entity.Property(t => t.SessionId).HasColumnName("session_id");
            entity.Property(t => t.TokenHash).HasColumnName("token_hash").IsRequired();
            entity.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_token_hash");
            entity.Property(t => t.IssuedAt).HasColumnName("issued_at");
            entity.Property(t => t.UsedAt).HasColumnName("used_at");
            entity.HasOne<Session>().WithMany().HasForeignKey(t => t.SessionId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EventLogRow>(entity =>
        {
            entity.ToTable("event_log");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").UseIdentityAlwaysColumn();
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at");
            entity.Property(e => e.Type).HasColumnName("type").IsRequired();
            entity.Property(e => e.OrganizationId).HasColumnName("organization_id");
            entity.Property(e => e.UserId).HasColumnName("user_id");
            entity.Property(e => e.Ip).HasColumnName("ip").IsRequired();
            entity.Property(e => e.Detail).HasColumnName("detail");
            entity.HasIndex(e => e.OccurredAt).HasDatabaseName("ix_event_log_occurred_at");
        });

        ApplyTenantBoundary(modelBuilder);
    }

    /// <summary>
    /// Reads the context only when a business record is written (plan 0003, L-2): sign-in, refresh and logout
    /// write sessions and events and need none. Moving a record to another organization is never allowed.
    /// </summary>
    private void GuardTenantWrites()
    {
        var writes = ChangeTracker.Entries()
            .Where(entry => entry.Entity is ITenantOwned && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();
        if (writes.Count == 0)
        {
            return;
        }

        foreach (var entry in writes.Where(entry => entry.State == EntityState.Modified))
        {
            var organization = entry.Property(nameof(ITenantOwned.OrganizationId));
            if (!Equals(organization.OriginalValue, organization.CurrentValue))
            {
                throw new TenantBoundaryException("A record cannot move to another organization.");
            }
        }

        if (systemScope.IsActive)
        {
            return;
        }

        var current = tenant.OrganizationId; // no context → TenantContextMissingException
        foreach (var entry in writes)
        {
            if (OrganizationOf(entry) != current)
            {
                throw new TenantBoundaryException("A record of another organization cannot be written.");
            }
        }
    }

    private static Guid OrganizationOf(EntityEntry entry) =>
        entry.State == EntityState.Added
            ? ((ITenantOwned)entry.Entity).OrganizationId
            : (Guid)entry.Property(nameof(ITenantOwned.OrganizationId)).OriginalValue!;

    /// <summary>Filter + concurrency token on every ITenantOwned entity (ADR-0004).</summary>
    private void ApplyTenantBoundary(ModelBuilder modelBuilder)
    {
        var current = Expression.Property(Expression.Constant(this), nameof(CurrentOrganizationId));
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(type => typeof(ITenantOwned).IsAssignableFrom(type.ClrType)))
        {
            var entity = Expression.Parameter(entityType.ClrType, "entity");
            var filter = Expression.Lambda(
                Expression.Equal(Expression.Property(entity, nameof(ITenantOwned.OrganizationId)), current), entity);
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(filter);
            modelBuilder.Entity(entityType.ClrType).Property(nameof(ITenantOwned.OrganizationId)).IsConcurrencyToken();
        }
    }

    private static Role ParseRole(string code) =>
        Roles.TryParse(code, out var role) ? role : throw new InvalidOperationException("Unknown role code in users.role.");
}

/// <summary>A write crossed the organization boundary (spec 0003, Req 1): a programming error, never data.</summary>
public sealed class TenantBoundaryException(string message) : InvalidOperationException(message);
