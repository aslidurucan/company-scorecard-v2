using Mediator;
using Scorecard.Api.Access;
using Scorecard.Application.Identity;

namespace Scorecard.Api.Users;

/// <summary>
/// Ayarlar → Kullanıcılar (spec 0003, Req 6; spec 0009; spec 0011, Req 1). Need a session (fallback policy); the role check is the pipeline's.
/// The id has no route constraint: a malformed id reaches the handler after the role check and gets the same 404.
/// </summary>
public static class UserEndpoints
{
    public const string StaleType = "urn:scorecard:users:stale";
    public const string InvalidStateType = "urn:scorecard:users:invalid-state";

    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/users", async (IMediator mediator, CancellationToken cancellationToken) =>
            Results.Ok(await mediator.Send(new ListUsersQuery(), cancellationToken)));
        app.MapGet("/api/users/{id}", async (string id, IMediator mediator, CancellationToken cancellationToken) =>
            Results.Ok(await mediator.Send(new GetUserQuery(id), cancellationToken)));
        app.MapPost("/api/users/{id}/role", async (string id, RoleRequest body, IMediator mediator, CancellationToken cancellationToken) =>
            (await mediator.Send(new ChangeUserRoleCommand(id, body.Role, body.Version), cancellationToken)).ToResponse(Results.Ok, StaleType, InvalidStateType));
        app.MapPost("/api/users/{id}/disable", async (string id, VersionRequest body, IMediator mediator, CancellationToken cancellationToken) =>
            (await mediator.Send(new DisableUserCommand(id, body.Version), cancellationToken)).ToResponse(Results.Ok, StaleType, InvalidStateType));
        app.MapPost("/api/users/{id}/enable", async (string id, VersionRequest body, IMediator mediator, CancellationToken cancellationToken) =>
            (await mediator.Send(new EnableUserCommand(id, body.Version), cancellationToken)).ToResponse(Results.Ok, StaleType, InvalidStateType));
        app.MapPost("/api/users/{id}/password-reset", async (string id, PasswordResetRequest body, IMediator mediator, CancellationToken cancellationToken) =>
            (await mediator.Send(new CreatePasswordResetLinkCommand(id, body.Version, body.PendingId), cancellationToken)).ToResponse(Results.Ok, StaleType, InvalidStateType));
        return app;
    }

    /// <param name="Version">The version the screen showed.</param>
    public sealed record RoleRequest(string? Role, int? Version);

    public sealed record VersionRequest(int? Version);

    /// <param name="PendingId">The pending link the screen showed; null: none.</param>
    public sealed record PasswordResetRequest(int? Version, Guid? PendingId);
}
