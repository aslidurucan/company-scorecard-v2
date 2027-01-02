using System.Text.Json;
using Mediator;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;
using StackExchange.Redis;

namespace Scorecard.Api.Auth;

/// <summary>
/// The sign-in endpoints (spec 0002; plan, uç sözleşmesi). Anonymous by design; refresh and logout are
/// authenticated by the refresh cookie and require <see cref="CsrfHeader"/> (SameSite=Strict besides).
/// </summary>
public static class AuthEndpoints
{
    public const string RefreshCookie = "__Host-scorecard-refresh";
    public const string CsrfHeader = "X-Requested-With";
    public const string CsrfValue = "scorecard";

    public const string InvalidCredentialsType = "urn:scorecard:auth:invalid-credentials";
    public const string LockedType = "urn:scorecard:auth:locked";
    public const string RateLimitedType = "urn:scorecard:auth:rate-limited";
    public const string UnauthorizedType = "urn:scorecard:auth:unauthorized";
    public const string UnavailableType = "urn:scorecard:unavailable";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").AllowAnonymous();
        group.MapPost("/login", LoginAsync);
        group.MapPost("/refresh", RefreshAsync);
        group.MapPost("/logout", LogoutAsync);
        return app;
    }

    /// <summary>The client address after ForwardedHeaders; an unknown address shares one bucket (fail closed).</summary>
    public static string ClientIp(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null)
        {
            return "unknown";
        }

        return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
    }

    public static IResult Problem(int status, string type, string title, TimeSpan? retryAfter = null) =>
        new ProblemResult(status, type, title, retryAfter);

    private static async Task<IResult> LoginAsync(HttpContext context, IMediator mediator, LoginThrottlePolicy policy, CancellationToken cancellationToken)
    {
        var credentials = await ReadCredentialsAsync(context.Request, cancellationToken);
        var result = await mediator.Send(new LoginCommand(credentials.Email, credentials.Password, ClientIp(context)), cancellationToken);
        return result.Status switch
        {
            LoginStatus.Succeeded => SignedIn(context, result.Session!),
            LoginStatus.Locked => Problem(StatusCodes.Status429TooManyRequests, LockedType,
                "Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin.", policy.LockDuration),
            LoginStatus.RateLimited => Problem(StatusCodes.Status429TooManyRequests, RateLimitedType,
                "Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.", policy.IpWindow),
            _ => Problem(StatusCodes.Status401Unauthorized, InvalidCredentialsType, "E-posta veya parola hatalı."),
        };
    }

    private static async Task<IResult> RefreshAsync(HttpContext context, IMediator mediator, CancellationToken cancellationToken)
    {
        if (!HasCsrfHeader(context.Request))
        {
            return Unauthorized();
        }

        var result = await mediator.Send(new RefreshCommand(context.Request.Cookies[RefreshCookie], ClientIp(context)), cancellationToken);
        if (result.Session is null)
        {
            DeleteRefreshCookie(context);
            return Unauthorized();
        }

        return SignedIn(context, result.Session);
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, IMediator mediator, CancellationToken cancellationToken)
    {
        if (!HasCsrfHeader(context.Request))
        {
            return Unauthorized();
        }

        // A failure (Redis or PostgreSQL down) throws before this line: 503, and the cookie stays (ADR-0003).
        await mediator.Send(new LogoutCommand(context.Request.Cookies[RefreshCookie], ClientIp(context)), cancellationToken);
        DeleteRefreshCookie(context);
        return Results.NoContent();
    }

    private static bool HasCsrfHeader(HttpRequest request) =>
        string.Equals(request.Headers[CsrfHeader], CsrfValue, StringComparison.Ordinal);

    internal static IResult Unauthorized() =>
        Problem(StatusCodes.Status401Unauthorized, UnauthorizedType, "Oturum geçersiz ya da sona erdi.");

    private static CookieOptions RefreshCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };

    private static void DeleteRefreshCookie(HttpContext context) =>
        context.Response.Cookies.Delete(RefreshCookie, RefreshCookieOptions());

    internal static IResult SignedIn(HttpContext context, SignedIn session)
    {
        var options = RefreshCookieOptions();
        options.Expires = session.RefreshExpiresAt;
        context.Response.Cookies.Append(RefreshCookie, session.RefreshToken, options);
        return Results.Ok(new SignedInResponse(
            session.AccessToken.Value,
            session.AccessToken.ExpiresAt,
            new ProfileResponse(session.Profile.Name, session.Profile.Role, session.Profile.OrganizationName, session.Profile.Permissions)));
    }

    /// <summary>Malformed, missing or empty: all are empty credentials, answered like a wrong password (AC-2).</summary>
    private static async Task<CredentialsRequest> ReadCredentialsAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await request.ReadFromJsonAsync<CredentialsRequest>(cancellationToken) ?? CredentialsRequest.Empty;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or BadHttpRequestException)
        {
            return CredentialsRequest.Empty;
        }
    }

    private sealed record CredentialsRequest(string? Email, string? Password)
    {
        public static CredentialsRequest Empty { get; } = new(null, null);
    }

    /// <param name="Permissions">The role's permission codes (spec 0003): the client filters its menu; the server decides.</param>
    public sealed record ProfileResponse(string Name, string Role, string OrganizationName, IReadOnlyList<string> Permissions);

    public sealed record SignedInResponse(string AccessToken, DateTimeOffset ExpiresAt, ProfileResponse Profile);

    /// <summary>A fixed ProblemDetails body: no trace id, so equal failures give byte-equal answers (AC-2).</summary>
    private sealed class ProblemResult(int status, string type, string title, TimeSpan? retryAfter) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = status;
            if (retryAfter is { } delay)
            {
                httpContext.Response.Headers.RetryAfter = ((int)delay.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return httpContext.Response.WriteAsJsonAsync(new { type, title, status }, options: null, contentType: "application/problem+json");
        }
    }
}

/// <summary>
/// PostgreSQL or Redis unreachable → 503 (fail closed): no unchecked sign-in, no unchecked session.
/// Anything else stays a plain 500 without internal detail (docs/security.md).
/// </summary>
public sealed class DependencyUnavailableHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (!IsDependencyFailure(exception) || httpContext.Response.HasStarted)
        {
            return false;
        }

        await AuthEndpoints.Problem(StatusCodes.Status503ServiceUnavailable, AuthEndpoints.UnavailableType,
            "Hizmet şu anda kullanılamıyor.").ExecuteAsync(httpContext);
        return true;
    }

    private static bool IsDependencyFailure(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is NpgsqlException or RedisException or RedisTimeoutException)
            {
                return true;
            }
        }

        return false;
    }
}
