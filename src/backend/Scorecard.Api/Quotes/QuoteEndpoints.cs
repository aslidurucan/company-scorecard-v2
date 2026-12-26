using Mediator;
using Scorecard.Api.Access;
using Scorecard.Application.Quotes;

namespace Scorecard.Api.Quotes;

/// <summary>
/// Teklif Hattı (spec 0004). Need a session (fallback policy); the role check is the pipeline's. Ids have no route
/// constraint and fields arrive as text, so a malformed one is answered by the handler, after the role check.
/// </summary>
public static class QuoteEndpoints
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/quotes", async (string? status, string? owner, string? before, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new ListQuotesQuery(status, owner, before), ct)).ToResponse(Results.Ok));
        app.MapGet("/api/quotes/owners", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListQuoteOwnersQuery(), ct)));
        app.MapGet("/api/quotes/{id}", async (string id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetQuoteQuery(id), ct)));
        app.MapPost("/api/quotes", async (QuoteRequest body, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new OpenQuoteCommand(body.ToInput()), ct)).ToResponse(saved => Results.Created($"/api/quotes/{saved.Id}", saved)));
        app.MapPut("/api/quotes/{id}/draft", async (string id, QuoteRequest body, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new EditDraftCommand(id, body.Version, body.ToInput()), ct)).ToResponse(Results.Ok));
        app.MapPost("/api/quotes/{id}/send", async (string id, VersionRequest body, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new SendQuoteCommand(id, body.Version), ct)).ToResponse(Results.Ok));
        app.MapPost("/api/quotes/{id}/revisions", async (string id, RevisionRequest body, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new AddRevisionCommand(id, body.Version, body.Amount, body.ValidUntil, body.Note), ct)).ToResponse(Results.Ok));
        return app;
    }

    /// <param name="Version">For a draft's edit only.</param>
    public sealed record QuoteRequest(
        int? Version, string? CustomerId, string? CustomerTitle, string? Title, string? Amount, string? ValidUntil, string? Note, string? OwnerId)
    {
        public QuoteInput ToInput() => new(CustomerId, CustomerTitle, Title, Amount, ValidUntil, Note, OwnerId);
    }

    public sealed record VersionRequest(int? Version);

    public sealed record RevisionRequest(int? Version, string? Amount, string? ValidUntil, string? Note);
}
