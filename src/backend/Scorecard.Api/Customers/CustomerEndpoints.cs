using Mediator;
using Scorecard.Application.Customers;

namespace Scorecard.Api.Customers;

/// <summary>The quote form's customer search (spec 0004, Req 3); the role check is the pipeline's.</summary>
public static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/customers", async (string? q, IMediator mediator, CancellationToken cancellationToken) =>
            Results.Ok(await mediator.Send(new SearchCustomersQuery(q), cancellationToken)));
        return app;
    }
}
