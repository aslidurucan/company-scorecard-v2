using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Application.Common;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using Npgsql;
using Shouldly;

namespace Scorecard.IntegrationTests;

/// <summary>
/// Spec 0003, AC-6 (Req 1; ADR-0004): the organization boundary holds without a single "where" in the code —
/// reads are filtered, writes outside the organization fail, and no context means no data.
/// </summary>
[Trait("Category", "Integration")]
public class TenantFilterTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UnfilteredQuery_SeesOwnOrganizationOnly()
    {
        var (boreas, kuzey) = await OrganizationsAsync();
        await using var scope = factory.CreateScopeAs(new TestPrincipal(Guid.NewGuid(), boreas, Role.Sahip));
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();

        var users = await db.Users.ToListAsync(Ct); // no organization condition written

        users.Count.ShouldBe(4);
        users.ShouldAllBe(user => user.OrganizationId == boreas);
        (await db.Users.CountAsync(user => user.OrganizationId == kuzey, Ct)).ShouldBe(0); // asking for it does not help
    }

    [Fact]
    public async Task NoContext_QueryFails()
    {
        await using var scope = factory.CreateScopeAs(null);
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();

        var failure = await Should.ThrowAsync<Exception>(() => db.Users.ToListAsync(Ct));

        Chain(failure).ShouldContain(exception => exception is TenantContextMissingException);
    }

    [Fact]
    public async Task WriteToOtherOrganization_Fails()
    {
        var (boreas, kuzey) = await OrganizationsAsync();
        await using var scope = factory.CreateScopeAs(new TestPrincipal(Guid.NewGuid(), boreas, Role.Sahip));
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var email = $"{Guid.NewGuid():N}@kuzey.test";
        db.Users.Add(User.Create(kuzey, email, "Sızan Kayıt", Role.Satis, "hash"));

        await Should.ThrowAsync<TenantBoundaryException>(() => db.SaveChangesAsync(Ct));

        (await CountUsersWithEmailAsync(email)).ShouldBe(0);
    }

    /// <summary>A stub with another organization's user id, claiming our organization: 0 rows, never their row (M-1).</summary>
    [Theory]
    [InlineData(EntityState.Modified)]
    [InlineData(EntityState.Deleted)]
    public async Task StubUpdateOrDeleteOfOtherOrganization_Fails(EntityState state)
    {
        var (boreas, _) = await OrganizationsAsync();
        var target = await UserIdAsync("satis@kuzey.test");
        await using var scope = factory.CreateScopeAs(new TestPrincipal(Guid.NewGuid(), boreas, Role.Sahip));
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var stub = User.Create(boreas, "stub@boreas.test", "Ele Geçirildi", Role.Sahip, "hash");
        typeof(User).GetProperty(nameof(User.Id))!.SetValue(stub, target); // a hand-made entity, never loaded
        db.Users.Attach(stub).State = state;

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));

        (await DisplayNameAsync(target)).ShouldBe("Bora Tunç");
    }

    [Fact]
    public async Task MovingToOtherOrganization_Fails()
    {
        var (boreas, kuzey) = await OrganizationsAsync();
        await using var scope = factory.CreateScopeAs(new TestPrincipal(Guid.NewGuid(), boreas, Role.Sahip));
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var own = await db.Users.SingleAsync(user => user.Email == "finans@boreas.test", Ct);
        db.Entry(own).Property(user => user.OrganizationId).CurrentValue = kuzey;

        await Should.ThrowAsync<TenantBoundaryException>(() => db.SaveChangesAsync(Ct));

        (await OrganizationOfAsync("finans@boreas.test")).ShouldBe(boreas);
    }

    /// <summary>The system scope is per DI scope (plan, L-3): open in one, the other still needs a context.</summary>
    [Fact]
    public async Task SystemScopeInOneScope_DoesNotRelaxAnother()
    {
        var (boreas, _) = await OrganizationsAsync();
        await using var seeding = factory.CreateScopeAs(null);
        using var open = seeding.ServiceProvider.GetRequiredService<TenantSystemScope>().Begin();

        await using var other = factory.CreateScopeAs(null);
        var db = other.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var email = $"{Guid.NewGuid():N}@boreas.test";
        db.Users.Add(User.Create(boreas, email, "Bağlamsız", Role.Satis, "hash"));

        var failure = await Should.ThrowAsync<Exception>(() => db.SaveChangesAsync(Ct));

        Chain(failure).ShouldContain(exception => exception is TenantContextMissingException);
        (await CountUsersWithEmailAsync(email)).ShouldBe(0);
    }

    private static IEnumerable<Exception> Chain(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            yield return exception;
        }
    }

    private async Task<(Guid Boreas, Guid Kuzey)> OrganizationsAsync() =>
        (await ScalarAsync<Guid>("SELECT id FROM organizations WHERE name = @p", "Boreas Mühendislik"),
         await ScalarAsync<Guid>("SELECT id FROM organizations WHERE name = @p", "Kuzey Enerji"));

    private Task<Guid> UserIdAsync(string email) => ScalarAsync<Guid>("SELECT id FROM users WHERE email = @p", email);

    private Task<Guid> OrganizationOfAsync(string email) => ScalarAsync<Guid>("SELECT organization_id FROM users WHERE email = @p", email);

    private Task<string> DisplayNameAsync(Guid id) => ScalarAsync<string>("SELECT display_name FROM users WHERE id = @p", id);

    private Task<long> CountUsersWithEmailAsync(string email) => ScalarAsync<long>("SELECT count(*) FROM users WHERE email = @p", email);

    /// <summary>Straight to the database, around the application: what is really stored.</summary>
    private async Task<T> ScalarAsync<T>(string sql, object parameter)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("p", parameter);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }
}
