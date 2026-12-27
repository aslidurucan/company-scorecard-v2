using Mediator;
using Scorecard.Api.Access;
using Scorecard.Application.Jobs;

namespace Scorecard.Api.Jobs;

/// <summary>İşler ve Gelir (spec 0006): reading only; a job is opened by winning its quote.</summary>
public static class JobEndpoints
{
    public static IEndpointRouteBuilder MapJobEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/jobs", async (string? before, IMediator mediator, CancellationToken ct) =>
            (await mediator.Send(new ListJobsQuery(before), ct)).ToResponse(Results.Ok));
        app.MapGet("/api/jobs/{id}", async (string id, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetJobQuery(id), ct)));
        return app;
    }
}
