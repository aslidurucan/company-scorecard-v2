using System.Globalization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Api.Operations;

/// <summary>
/// The operator's commands on the server (spec 0008, Req 1; ADR-0005; spec 0011, Req 2; ADR-0007): no web server, no migration, the same in every
/// environment. Results go to stdout; warnings, errors and logs to stderr. Exit code: 0 done, 1 refused or could not
/// run, 2 wrong usage.
/// </summary>
public static class OperatorCommand
{
    public const string Open = "open-organization";
    public const string RenewFirst = "renew-first-invitation";
    public const string ResetOwnerPassword = "reset-owner-password";

    private const int Done = 0;
    private const int Refused = 1;
    private const int WrongUsage = 2;

    private const string FirstOwnerLink = "İlk sahibin davet bağlantısı";

    private const string Usage =
        "Kullanım:\n"
        + "  " + Open + " --name <kurum adı> --owner-name <ad soyad> --owner-email <e-posta>\n"
        + "  " + RenewFirst + " --organization <kurum kimliği>\n"
        + "  " + ResetOwnerPassword + " --owner-email <e-posta>";

    /// <summary>
    /// A first argument that is no option is meant as a command, a misspelled one too: it must never start the web server.
    /// </summary>
    public static bool IsCommand(IReadOnlyList<string> args) => args.Count > 0 && !args[0].StartsWith('-') && !args[0].StartsWith('/');

    /// <summary>appsettings.json and environment variables only: a command-line value never becomes a setting.</summary>
    public static IConfiguration Configuration() => new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: true)
        .AddEnvironmentVariables()
        .Build();

    public static async Task<int> RunAsync(
        IReadOnlyList<string> args, IConfiguration configuration, TimeProvider clock, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        string[]? names = args[0] switch
        {
            Open => ["--name", "--owner-name", "--owner-email"],
            RenewFirst => ["--organization"],
            ResetOwnerPassword => ["--owner-email"],
            _ => null,
        };
        if (names is null || ReadOptions(args, names) is not { } options)
        {
            await error.WriteLineAsync(Usage);
            return WrongUsage;
        }

        if (PublicAddress(configuration["App:PublicUrl"]) is not { } address)
        {
            await error.WriteLineAsync("Hata: App__PublicUrl tanımlı değil ya da https (yerelde http) bir site adresi değil. Hiçbir şey yazılmadı.");
            return Refused;
        }

        try
        {
            await using var services = Services(configuration, clock);
            await using var scope = services.CreateAsyncScope();
            var provider = scope.ServiceProvider;
            return args[0] switch
            {
                Open => await OpenAsync(provider.GetRequiredService<OrganizationOpening>(), options, address, output, error, cancellationToken),
                RenewFirst => await RenewAsync(provider.GetRequiredService<OrganizationOpening>(), options, address, output, error, cancellationToken),
                _ => await ResetOwnerPasswordAsync(provider.GetRequiredService<OwnerPasswordReset>(), options, address, output, error, cancellationToken),
            };
        }
        catch (Exception exception)
        {
            await error.WriteLineAsync("Hata: " + Reason(exception));
            return Refused;
        }
    }

    /// <summary>
    /// The command's own services: no session, so no <see cref="ICurrentPrincipal"/>, no organization context and no
    /// Mediator. EF's own error logs are off: they carry stack traces, and the reason is written here in one line.
    /// </summary>
    private static ServiceProvider Services(IConfiguration configuration, TimeProvider clock)
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddLogging(logging => logging
            .SetMinimumLevel(LogLevel.Warning)
            .AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None)
            .AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace));
        services.AddInfrastructure(configuration);
        services.Replace(ServiceDescriptor.Scoped<ITenantContext, NoTenantContext>());
        services.AddScoped<OrganizationOpening>();
        services.AddScoped<OwnerPasswordReset>();
        return services.BuildServiceProvider();
    }

    private static async Task<int> OpenAsync(
        OrganizationOpening opening, Dictionary<string, string> options, Uri address, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var result = await opening.OpenAsync(options["--name"], options["--owner-name"], options["--owner-email"], cancellationToken);
        if (result.Error is { } refused)
        {
            await error.WriteLineAsync("Hata: kurum açılmadı. " + (refused.Kind == ErrorKind.Validation
                ? string.Join(" ", refused.Fields.Select(field => FieldText(field.Key, field.Value)))
                : "Kayıt bu arada değişti; yeniden deneyin."));
            return Refused;
        }

        var opened = result.Value;
        if (opened.NameTaken)
        {
            await error.WriteLineAsync("Uyarı: aynı adla başka bir kurum daha var.");
        }

        await output.WriteLineAsync($"Kurum açıldı. Kurum kimliği (saklayın): {opened.OrganizationId}");
        await WriteLinkAsync(output, FirstOwnerLink, address, "/davet", opened.Token, opened.ExpiresAt);
        return Done;
    }

    private static async Task<int> RenewAsync(
        OrganizationOpening opening, Dictionary<string, string> options, Uri address, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(options["--organization"], out var organizationId))
        {
            await error.WriteLineAsync("Hata: --organization bir kurum kimliği değil.");
            return Refused;
        }

        var result = await opening.RenewFirstInvitationAsync(organizationId, cancellationToken);
        if (result.Error is { } refused)
        {
            await error.WriteLineAsync("Hata: davet yenilenmedi. " + (refused.Kind == ErrorKind.InvalidState
                ? "Bu kimlikle kurum yok ya da kurumun artık kullanıcısı var."
                : "Kayıt bu arada değişti; yeniden deneyin."));
            return Refused;
        }

        await output.WriteLineAsync("Davet yenilendi; eski bağlantı artık geçersiz.");
        await WriteLinkAsync(output, FirstOwnerLink, address, "/davet", result.Value.Token, result.Value.ExpiresAt);
        return Done;
    }

    private static async Task<int> ResetOwnerPasswordAsync(
        OwnerPasswordReset resets, Dictionary<string, string> options, Uri address, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var result = await resets.CreateAsync(options["--owner-email"], cancellationToken);
        if (result.Error is not null || result.Value is not { Token: { } token, ExpiresAt: { } expiresAt })
        {
            await error.WriteLineAsync("Hata: bağlantı üretilmedi. " + (result.Error is not null
                ? "Kayıt bu arada değişti; yeniden deneyin."
                : result.Value.Answer switch
                {
                    OwnerPasswordResetAnswer.UnknownEmail => "Bu e-postayla bir kullanıcı yok.",
                    OwnerPasswordResetAnswer.NotAnOwner => "Bu kullanıcı kurumunun sahibi değil; bağlantıyı kurumun sahibi üretir.",
                    OwnerPasswordResetAnswer.Disabled => "Bu kullanıcı devre dışı.",
                    _ => "Kurumun başka bir etkin sahibi var; bağlantıyı o üretir.",
                }));
            return Refused;
        }

        await output.WriteLineAsync("Parola yenileme bağlantısı üretildi; önceki bağlantı varsa artık geçersiz.");
        await WriteLinkAsync(output, "Parola yenileme bağlantısı", address, "/parola-yenile", token, expiresAt);
        return Done;
    }

    /// <summary>The link follows the #: the browser never sends that part, so no server log can hold it (ADR-0005).</summary>
    private static async Task WriteLinkAsync(TextWriter output, string label, Uri address, string path, string token, DateTimeOffset expiresAt)
    {
        await output.WriteLineAsync($"{label} (bir daha gösterilmez): {new Uri(address, path)}#{token}");
        var local = TimeZoneInfo.ConvertTime(expiresAt, OrganizationCalendar.Zone);
        await output.WriteLineAsync($"Son geçerlilik: {local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)}");
    }

    /// <summary>Every option exactly once, each with a value; anything else is null.</summary>
    private static Dictionary<string, string>? ReadOptions(IReadOnlyList<string> args, string[] names)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < args.Count; i += 2)
        {
            if (!names.Contains(args[i], StringComparer.Ordinal)
                || i + 1 == args.Count
                || args[i + 1].StartsWith("--", StringComparison.Ordinal)
                || !options.TryAdd(args[i], args[i + 1]))
            {
                return null;
            }
        }

        return options.Count == names.Length ? options : null;
    }

    /// <summary>The site's address: https, or http on this machine only. A link over plain http would carry the secret in clear.</summary>
    private static Uri? PublicAddress(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
        && address is { PathAndQuery: "/", Fragment: "", UserInfo: "" }
            ? address
            : null;

    private static string FieldText(string field, string reason) => (field switch
    {
        OrganizationOpening.NameField => "--name: ",
        OrganizationOpening.OwnerNameField => "--owner-name: ",
        _ => "--owner-email: ",
    }) + reason switch
    {
        FieldReason.Required => "boş olamaz.",
        FieldReason.TooLong => "en çok 200 karakter olabilir.",
        FieldReason.AlreadyMember => "bu e-posta zaten bir kullanıcıya ait.",
        _ => "geçersiz.",
    };

    /// <summary>One line, without a stack trace or the database's own text, which can hold row values.</summary>
    private static string Reason(Exception exception)
    {
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is PostgresException postgres)
            {
                return $"veritabanı işlemi reddetti (SQLSTATE {postgres.SqlState}).";
            }

            if (cause is NpgsqlException or TimeoutException)
            {
                return "veritabanına ulaşılamadı.";
            }
        }

        return exception is InvalidOperationException
            ? exception.Message.ReplaceLineEndings(" ")
            : $"komut çalışamadı ({exception.GetType().Name}).";
    }
}
