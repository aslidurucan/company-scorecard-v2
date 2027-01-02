using Mediator;
using Scorecard.Api.Access;
using Scorecard.Api.Auth;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;

namespace Scorecard.Api.PasswordResets;

/// <summary>
/// Setting a new password with a link (spec 0011, ADR-0007): anonymous, authenticated by the link. It comes in the body,
/// never in an address: addresses are logged. An owner makes the link at <c>/api/users/{id}/password-reset</c>.
/// </summary>
public static class PasswordResetEndpoints
{
    public const string InvalidType = "urn:scorecard:password-resets:invalid";
    public const string RateLimitedType = "urn:scorecard:password-resets:rate-limited";

    public static IEndpointRouteBuilder MapPasswordResetEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/password-resets/preview", async (PreviewRequest body, HttpContext context, IMediator mediator, LoginThrottlePolicy policy, CancellationToken ct) =>
        {
            var preview = await mediator.Send(new PreviewPasswordResetQuery(body.Token, AuthEndpoints.ClientIp(context)), ct);
            return Answer(preview.Answer, policy, () => Results.Ok(preview.Reset));
        }).AllowAnonymous();
        app.MapPost("/api/password-resets/complete", async (CompleteRequest body, HttpContext context, IMediator mediator, LoginThrottlePolicy policy, CancellationToken ct) =>
            (await mediator.Send(new CompletePasswordResetCommand(body.Token, body.Password, AuthEndpoints.ClientIp(context)), ct))
                .ToResponse(answer => Answer(answer, policy, Results.NoContent))).AllowAnonymous();
        return app;
    }

    /// <summary>Fixed bodies (no trace id): every reason a link is invalid gives the same bytes (Req 4).</summary>
    private static IResult Answer(PasswordResetAnswer answer, LoginThrottlePolicy policy, Func<IResult> ok) => answer switch
    {
        PasswordResetAnswer.Ok => ok(),
        PasswordResetAnswer.RateLimited => AuthEndpoints.Problem(StatusCodes.Status429TooManyRequests, RateLimitedType,
            "Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.", policy.IpWindow),
        _ => AuthEndpoints.Problem(StatusCodes.Status404NotFound, InvalidType, "Bu bağlantı geçerli değil."),
    };

    public sealed record PreviewRequest(string? Token);

    public sealed record CompleteRequest(string? Token, string? Password);
}
