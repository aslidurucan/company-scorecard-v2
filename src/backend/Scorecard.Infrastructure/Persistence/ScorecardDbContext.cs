using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Audit;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// The single database (ADR-0001). Spec 0002 adds Tenancy &amp; Identity's tables and the append-only
/// event_log (BR-21: a trigger rejects UPDATE, DELETE and TRUNCATE, see the InitialIdentity migration).
/// Names are snake_case, given explicitly (no naming-convention package, plan 0002 I-1).
/// </summary>
public sealed class ScorecardDbContext(DbContextOptions<ScorecardDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<RefreshTokenRow> RefreshTokens => Set<RefreshTokenRow>();

    public DbSet<EventLogRow> EventLog => Set<EventLogRow>();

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
    }

    private static Role ParseRole(string code) =>
        Roles.TryParse(code, out var role) ? role : throw new InvalidOperationException("Unknown role code in users.role.");
}
