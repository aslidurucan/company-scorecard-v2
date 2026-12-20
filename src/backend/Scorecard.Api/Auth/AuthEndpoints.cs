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

    internal static IResult SignedIn(HttpContext context, SignedIn session)
    {
        context.Response.Cookies.Append(RefreshCookie, session.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = session.RefreshExpiresAt,
            IsEssential = true,
        });
        return Results.Ok(new SignedInResponse(
            session.AccessToken.Value,
            session.AccessToken.ExpiresAt,
            new ProfileResponse(session.Profile.Name, session.Profile.Role, session.Profile.OrganizationName)));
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

    public sealed record ProfileResponse(string Name, string Role, string OrganizationName);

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
