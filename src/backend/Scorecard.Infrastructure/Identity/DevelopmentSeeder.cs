using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Scorecard.Domain.Identity;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.Identity;

public sealed record SeedUser(string Organization, string Email, string DisplayName, Role Role);

/// <summary>
/// Development data (spec 0002, Req 12): two organizations, one user of each role in each. One e-mail scheme,
/// <c>&lt;role&gt;@boreas.test</c> / <c>&lt;role&gt;@kuzey.test</c> (.test is a reserved domain); load/smoke.js uses it too.
/// The password comes from configuration (Seed:Password, at least 12 characters); there is no default.
/// Only the Development environment seeds: Production never does. It runs at startup with no session, so it
/// writes inside the system scope (spec 0003, ADR-0004).
/// </summary>
public sealed class DevelopmentSeeder(
    ScorecardDbContext db,
    TenantSystemScope systemScope,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<DevelopmentSeeder> logger)
{
    public const int MinimumPasswordLength = 12;
    public const string Boreas = "Boreas Mühendislik";
    public const string Kuzey = "Kuzey Enerji";

    public static IReadOnlyList<SeedUser> Users { get; } =
    [
        new(Boreas, "sahip@boreas.test", "Selim Boreas", Role.Sahip),
        new(Boreas, "satis@boreas.test", "Derya Akın", Role.Satis),
        new(Boreas, "finans@boreas.test", "Emre Yılmaz", Role.Finans),
        new(Boreas, "goruntuleyici@boreas.test", "Gül Ilgaz", Role.Goruntuleyici),
        new(Kuzey, "sahip@kuzey.test", "Ayla Kuzey", Role.Sahip),
        new(Kuzey, "satis@kuzey.test", "Bora Tunç", Role.Satis),
        new(Kuzey, "finans@kuzey.test", "Canan Işık", Role.Finans),
        new(Kuzey, "goruntuleyici@kuzey.test", "Deniz Er", Role.Goruntuleyici),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        var password = configuration["Seed:Password"];
        if (string.IsNullOrEmpty(password) || password.Length < MinimumPasswordLength)
        {
            logger.LogWarning(
                "Hazır veri yüklenmedi: Seed__Password tanımlı değil ya da {MinimumLength} karakterden kısa.",
                MinimumPasswordLength);
            return;
        }

        if (await db.Organizations.AnyAsync(cancellationToken))
        {
            return; // idempotent
        }

        var organizations = Users.Select(user => user.Organization).Distinct(StringComparer.Ordinal)
            .ToDictionary(name => name, Organization.Create, StringComparer.Ordinal);
        db.Organizations.AddRange(organizations.Values);
        db.Users.AddRange(Users.Select(user => User.Create(
            organizations[user.Organization].Id, user.Email, user.DisplayName, user.Role, PasswordVerifier.Hash(password))));
        using (systemScope.Begin())
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Hazır veri yüklendi: {Organizations} kurum, {Users} kullanıcı.", organizations.Count, Users.Count);
    }
}
