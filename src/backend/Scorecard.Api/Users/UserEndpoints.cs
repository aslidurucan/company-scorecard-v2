using Mediator;
using Scorecard.Application.Identity;

namespace Scorecard.Api.Users;

/// <summary>
/// Ayarlar → Kullanıcılar (spec 0003, Req 6). Need a session (fallback policy); the role check is the pipeline's.
/// The id has no route constraint: a malformed id reaches the handler after the role check and gets the same 404.
/// </summary>
public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/users", async (IMediator mediator, CancellationToken cancellationToken) =>
            Results.Ok(await mediator.Send(new ListUsersQuery(), cancellationToken)));
        app.MapGet("/api/users/{id}", async (string id, IMediator mediator, CancellationToken cancellationToken) =>
            Results.Ok(await mediator.Send(new GetUserQuery(id), cancellationToken)));
        return app;
    }
}
