using Mediator;
using Scorecard.Api.Access;
using Scorecard.Api.Auth;
using Scorecard.Application.Identity;
using Scorecard.Domain.Identity;

namespace Scorecard.Api.Invitations;

/// <summary>
/// Invitations (spec 0008). The first four need a session (fallback policy) and the pipeline checks the role; preview and
/// accept are anonymous, authenticated by the link. The link comes in the body, never in an address: addresses are logged.
/// </summary>
public static class InvitationEndpoints
{
    public const string InvalidType = "urn:scorecard:invitations:invalid";
    public const string UnusableType = "urn:scorecard:invitations:unusable";
    public const string RateLimitedType = "urn:scorecard:invitations:rate-limited";
    public const string StaleType = "urn:scorecard:invitations:stale";

    public static IEndpointRouteBuilder MapInvitationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/invitations", async (InvitationRequest body, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new CreateInvitationCommand(body.Name, body.Email, body.Role), ct))
                .ToResponse(ready => Results.Created($"/api/invitations/{ready.Id}", ready), StaleType));
        app.MapGet("/api/invitations/{id}", async (string id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetInvitationQuery(id), ct)));
        app.MapPost("/api/invitations/{id}/renew", async (string id, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new RenewInvitationCommand(id), ct)).ToResponse(Results.Ok, StaleType));
        app.MapPost("/api/invitations/{id}/cancel", async (string id, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new CancelInvitationCommand(id), ct)).ToResponse(_ => Results.NoContent(), StaleType));

        app.MapPost("/api/invitations/preview", async (PreviewRequest body, HttpContext context, IMediator mediator, LoginThrottlePolicy policy, CancellationToken ct) =>
        {
            var preview = await mediator.Send(new PreviewInvitationQuery(body.Token, AuthEndpoints.ClientIp(context)), ct);
            return Answer(preview.Answer, policy, () => Results.Ok(preview.Invitation));
        }).AllowAnonymous();
        app.MapPost("/api/invitations/accept", async (AcceptRequest body, HttpContext context, IMediator mediator, LoginThrottlePolicy policy, CancellationToken ct) =>
            (await mediator.Send(new AcceptInvitationCommand(body.Token, body.Password, AuthEndpoints.ClientIp(context)), ct))
                .ToResponse(answer => Answer(answer, policy, Results.NoContent))).AllowAnonymous();
        return app;
    }

    /// <summary>Fixed bodies (no trace id): every reason a link is invalid gives the same bytes (Req 3).</summary>
    private static IResult Answer(InvitationAnswer answer, LoginThrottlePolicy policy, Func<IResult> ok) => answer switch
    {
        InvitationAnswer.Ok => ok(),
        InvitationAnswer.Unusable => AuthEndpoints.Problem(StatusCodes.Status409Conflict, UnusableType, "Bu davet kullanılamıyor."),
        InvitationAnswer.RateLimited => AuthEndpoints.Problem(StatusCodes.Status429TooManyRequests, RateLimitedType,
            "Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.", policy.IpWindow),
        _ => AuthEndpoints.Problem(StatusCodes.Status404NotFound, InvalidType, "Bu davet geçerli değil."),
    };

    public sealed record InvitationRequest(string? Name, string? Email, string? Role);

    public sealed record PreviewRequest(string? Token);

    public sealed record AcceptRequest(string? Token, string? Password);
}
