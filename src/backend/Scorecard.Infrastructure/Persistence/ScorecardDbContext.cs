using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Npgsql;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Identity;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Quotes;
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
    public const int MaxAttempts = 20;

    private const string UniqueViolation = "23505";
    private const string CustomerTitleIndex = "ux_customers_organization_id_normalized_title";
    private const string QuoteNumberIndex = "ux_quotes_organization_id_year_sequence";
    private const string RevisionNumberIndex = "ux_quote_revisions_quote_id_number";
    private const string JobNumberIndex = "ux_jobs_organization_id_sequence";
    private const string JobQuoteIndex = "ux_jobs_quote_id";
    private const string InvitationEmailIndex = "ux_invitations_organization_id_email";
    private const string UserEmailIndex = "ux_users_email";
    private const string PasswordResetUserIndex = "ux_password_resets_user_id";

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<RefreshTokenRow> RefreshTokens => Set<RefreshTokenRow>();

    public DbSet<EventLogRow> EventLog => Set<EventLogRow>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<QuoteRevision> QuoteRevisions => Set<QuoteRevision>();

    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<RevenueLine> RevenueLines => Set<RevenueLine>();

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

    public Task SaveAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);

    public async Task<Result<T>> ExecuteWithRetryAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            ChangeTracker.Clear(); // every attempt reads the records and their versions again
            await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var result = await work(cancellationToken);
                if (!result.IsSuccess)
                {
                    ChangeTracker.Clear();
                    return result; // disposing the transaction rolls it back
                }

                await SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
            catch (DbUpdateConcurrencyException)
            {
                ChangeTracker.Clear();
                return Error.Conflict;
            }
            catch (DbUpdateException exception) when (ViolatedIndex(exception) is RevisionNumberIndex or JobQuoteIndex or PasswordResetUserIndex)
            {
                ChangeTracker.Clear();
                return Error.Conflict;
            }
            catch (DbUpdateException exception) when (attempt < MaxAttempts && ViolatedIndex(exception) is QuoteNumberIndex or CustomerTitleIndex or JobNumberIndex or InvitationEmailIndex or UserEmailIndex)
            {
                // Another request took the number, the title or the e-mail first; its row is committed and visible now.
            }
        }
    }

    private static string? ViolatedIndex(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: UniqueViolation } violation ? violation.ConstraintName : null;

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
            entity.HasIndex(u => u.Email).IsUnique().HasDatabaseName(UserEmailIndex);
            entity.Property(u => u.DisplayName).HasColumnName("display_name").IsRequired();
            entity.Property(u => u.Role).HasColumnName("role").IsRequired()
                .HasConversion(role => role.Code(), code => ParseRole(code));
            entity.Property(u => u.PasswordHash).HasColumnName("password_hash").IsRequired();
            entity.Property(u => u.DisabledAt).HasColumnName("disabled_at");
            entity.Property(u => u.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Ignore(u => u.IsActive);
            entity.Ignore(u => u.IsActiveOwner);
            entity.HasOne<Organization>().WithMany().HasForeignKey(u => u.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invitation>(entity =>
        {
            entity.ToTable("invitations");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(i => i.OrganizationId).HasColumnName("organization_id");
            entity.Property(i => i.Email).HasColumnName("email").IsRequired();
            entity.Property(i => i.DisplayName).HasColumnName("display_name").IsRequired();
            entity.Property(i => i.Role).HasColumnName("role").IsRequired()
                .HasConversion(role => role.Code(), code => ParseRole(code));
            // A renewal changes the hash, so two operations on one invitation cannot both win (plan 0008, Risks 4).
            entity.Property(i => i.TokenHash).HasColumnName("token_hash").IsRequired().IsConcurrencyToken();
            entity.Property(i => i.ExpiresAt).HasColumnName("expires_at");
            entity.HasIndex(i => new { i.OrganizationId, i.Email }).IsUnique().HasDatabaseName(InvitationEmailIndex);
            entity.HasIndex(i => i.TokenHash).IsUnique().HasDatabaseName("ux_invitations_token_hash");
            entity.Property(i => i.IssuedBy).HasColumnName("issued_by_user_id");
            entity.HasIndex(i => i.IssuedBy).HasDatabaseName("ix_invitations_issued_by_user_id");
            entity.HasOne<User>().WithMany().HasForeignKey(i => i.IssuedBy).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Organization>().WithMany().HasForeignKey(i => i.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PasswordReset>(entity =>
        {
            entity.ToTable("password_resets");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(r => r.OrganizationId).HasColumnName("organization_id");
            entity.Property(r => r.UserId).HasColumnName("user_id");
            entity.Property(r => r.TokenHash).HasColumnName("token_hash").IsRequired();
            entity.Property(r => r.ExpiresAt).HasColumnName("expires_at");
            entity.Property(r => r.IssuedBy).HasColumnName("issued_by_user_id");
            entity.HasIndex(r => r.UserId).IsUnique().HasDatabaseName(PasswordResetUserIndex); // one link per person (spec 0011, Req 3)
            entity.HasIndex(r => r.TokenHash).IsUnique().HasDatabaseName("ux_password_resets_token_hash");
            entity.HasIndex(r => r.IssuedBy).HasDatabaseName("ix_password_resets_issued_by_user_id");
            entity.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(r => r.IssuedBy).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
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
            entity.Property(e => e.Ip).HasColumnName("ip");
            entity.Property(e => e.Detail).HasColumnName("detail");
            entity.HasIndex(e => e.OccurredAt).HasDatabaseName("ix_event_log_occurred_at");
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("customers");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(c => c.OrganizationId).HasColumnName("organization_id");
            entity.Property(c => c.Title).HasColumnName("title").IsRequired();
            entity.Property(c => c.NormalizedTitle).HasColumnName("normalized_title").IsRequired();
            entity.HasIndex(c => new { c.OrganizationId, c.NormalizedTitle }).IsUnique().HasDatabaseName(CustomerTitleIndex);
            entity.HasOne<Organization>().WithMany().HasForeignKey(c => c.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Quote>(entity =>
        {
            // BR-2 and BR-4 under the application: a final state always has its time, a loss always its reason.
            entity.ToTable("quotes", table =>
            {
                table.HasCheckConstraint("ck_quotes_closed_at", "(closed_at IS NOT NULL) = (status IN ('KAZANILDI', 'KAYBEDILDI', 'VAZGECILDI'))");
                table.HasCheckConstraint("ck_quotes_loss_reason", "(loss_reason IS NOT NULL) = (status = 'KAYBEDILDI')");
            });
            entity.HasKey(q => q.Id);
            entity.Property(q => q.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(q => q.OrganizationId).HasColumnName("organization_id");
            entity.Property(q => q.Year).HasColumnName("year");
            entity.Property(q => q.Sequence).HasColumnName("sequence");
            entity.Property(q => q.CustomerId).HasColumnName("customer_id");
            entity.Property(q => q.OwnerId).HasColumnName("owner_id");
            entity.Property(q => q.Title).HasColumnName("title").IsRequired();
            entity.Property(q => q.Status).HasColumnName("status").IsRequired()
                .HasConversion(status => status.Code(), code => ParseStatus(code));
            entity.Property(q => q.CurrentRevision).HasColumnName("current_revision");
            entity.Property(q => q.OpenedAt).HasColumnName("opened_at");
            entity.Property(q => q.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(q => q.ClosedAt).HasColumnName("closed_at");
            entity.Property(q => q.LossReason).HasColumnName("loss_reason")
                .HasConversion(reason => reason!.Value.Code(), code => ParseLossReason(code));
            entity.Property(q => q.ClosingNote).HasColumnName("closing_note");
            entity.HasIndex(q => new { q.OrganizationId, q.ClosedAt }).HasDatabaseName("ix_quotes_organization_id_closed_at");
            entity.Ignore(q => q.Number);
            entity.HasIndex(q => new { q.OrganizationId, q.Year, q.Sequence }).IsUnique().HasDatabaseName(QuoteNumberIndex);
            entity.HasIndex(q => q.OwnerId).HasDatabaseName("ix_quotes_owner_id");
            entity.HasOne<Organization>().WithMany().HasForeignKey(q => q.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Customer>().WithMany().HasForeignKey(q => q.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(q => q.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<QuoteRevision>(entity =>
        {
            entity.ToTable("quote_revisions", table => table.HasCheckConstraint("ck_quote_revisions_amount_positive", "amount > 0"));
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(r => r.OrganizationId).HasColumnName("organization_id");
            entity.Property(r => r.QuoteId).HasColumnName("quote_id");
            entity.Property(r => r.Number).HasColumnName("number");
            entity.Property(r => r.AmountValue).HasColumnName("amount").HasPrecision(18, 2);
            entity.Property(r => r.ValidUntil).HasColumnName("valid_until");
            entity.Property(r => r.Note).HasColumnName("note");
            entity.Property(r => r.CreatedAt).HasColumnName("created_at");
            entity.Ignore(r => r.Amount);
            entity.HasIndex(r => new { r.QuoteId, r.Number }).IsUnique().HasDatabaseName(RevisionNumberIndex);
            entity.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Quote>().WithMany().HasForeignKey(r => r.QuoteId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Job>(entity =>
        {
            entity.ToTable("jobs", table => table.HasCheckConstraint("ck_jobs_contract_amount_positive", "contract_amount > 0"));
            entity.HasKey(j => j.Id);
            entity.Property(j => j.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(j => j.OrganizationId).HasColumnName("organization_id");
            entity.Property(j => j.Sequence).HasColumnName("sequence");
            entity.Property(j => j.QuoteId).HasColumnName("quote_id");
            entity.Property(j => j.CustomerId).HasColumnName("customer_id");
            entity.Property(j => j.OwnerId).HasColumnName("owner_id");
            entity.Property(j => j.Title).HasColumnName("title").IsRequired();
            entity.Property(j => j.ContractAmountValue).HasColumnName("contract_amount").HasPrecision(18, 2);
            entity.Property(j => j.Distribution).HasColumnName("distribution").IsRequired()
                .HasConversion(distribution => distribution.Code(), code => ParseDistribution(code));
            entity.Property(j => j.Status).HasColumnName("status").IsRequired()
                .HasConversion(status => status.Code(), code => ParseJobStatus(code));
            entity.Property(j => j.OpenedAt).HasColumnName("opened_at");
            entity.Ignore(j => j.Number);
            entity.Ignore(j => j.ContractAmount);
            entity.HasIndex(j => new { j.OrganizationId, j.Sequence }).IsUnique().HasDatabaseName(JobNumberIndex);
            entity.HasIndex(j => j.QuoteId).IsUnique().HasDatabaseName(JobQuoteIndex); // BR-6: at most one job per quote
            entity.HasOne<Organization>().WithMany().HasForeignKey(j => j.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Quote>().WithMany().HasForeignKey(j => j.QuoteId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Customer>().WithMany().HasForeignKey(j => j.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(j => j.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RevenueLine>(entity =>
        {
            entity.ToTable("revenue_lines", table =>
            {
                table.HasCheckConstraint("ck_revenue_lines_amount_positive", "amount > 0");
                table.HasCheckConstraint("ck_revenue_lines_period_first_day", "EXTRACT(DAY FROM period) = 1");
            });
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(l => l.OrganizationId).HasColumnName("organization_id");
            entity.Property(l => l.JobId).HasColumnName("job_id");
            entity.Property(l => l.Period).HasColumnName("period").HasColumnType("date")
                .HasConversion(period => period.FirstDay, day => Period.Of(day));
            entity.Property(l => l.AmountValue).HasColumnName("amount").HasPrecision(18, 2);
            entity.Property(l => l.Status).HasColumnName("status").IsRequired()
                .HasConversion(status => status.Code(), code => ParseLineStatus(code));
            entity.Ignore(l => l.Amount);
            entity.HasIndex(l => l.JobId).HasDatabaseName("ix_revenue_lines_job_id");
            entity.HasOne<Organization>().WithMany().HasForeignKey(l => l.OrganizationId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Job>().WithMany().HasForeignKey(l => l.JobId).OnDelete(DeleteBehavior.Restrict);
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

    private static QuoteStatus ParseStatus(string code) =>
        QuoteStatuses.TryParse(code, out var status) ? status : throw new InvalidOperationException("Unknown status code in quotes.status.");

    private static LossReason ParseLossReason(string code) =>
        LossReasons.TryParse(code, out var reason) ? reason : throw new InvalidOperationException("Unknown reason code in quotes.loss_reason.");

    private static Distribution ParseDistribution(string code) =>
        JobCodes.TryParse(code, out Distribution distribution) ? distribution : throw new InvalidOperationException("Unknown code in jobs.distribution.");

    private static JobStatus ParseJobStatus(string code) =>
        JobCodes.TryParse(code, out JobStatus status) ? status : throw new InvalidOperationException("Unknown status code in jobs.status.");

    private static RevenueLineStatus ParseLineStatus(string code) =>
        JobCodes.TryParse(code, out RevenueLineStatus status) ? status : throw new InvalidOperationException("Unknown status code in revenue_lines.status.");

    private static Role ParseRole(string code) =>
        Roles.TryParse(code, out var role) ? role : throw new InvalidOperationException("Unknown role code in the role column.");
}

/// <summary>A write crossed the organization boundary (spec 0003, Req 1): a programming error, never data.</summary>
public sealed class TenantBoundaryException(string message) : InvalidOperationException(message);
