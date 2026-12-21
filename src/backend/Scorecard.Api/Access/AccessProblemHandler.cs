using Microsoft.AspNetCore.Diagnostics;
using Scorecard.Api.Auth;
using Scorecard.Application.Audit.Contracts;
using Scorecard.Application.Common;
using Scorecard.Domain.Audit;

namespace Scorecard.Api.Access;

/// <summary>
/// Spec 0003, Req 2, 4 and 5: function-level denial → 403, a record outside the organization (another
/// organization's, missing or malformed) → one identical 404. Both are recorded first; if the record cannot be
/// written the answer is 503 (fail closed). Bodies are fixed, with no trace id, so equal cases are byte-equal.
/// </summary>
public sealed class AccessProblemHandler(TimeProvider clock, ILogger<AccessProblemHandler> logger) : IExceptionHandler
{
    public const string ForbiddenType = "urn:scorecard:authz:forbidden";
    public const string NotFoundType = "urn:scorecard:not-found";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (SecurityEventType Type, Domain.Identity.Permission? Permission, string? RecordId, int Status, string ProblemType, string Title)? access = exception switch
        {
            ForbiddenException denied => (SecurityEventType.AccessDenied, denied.Permission, denied.RecordId,
                StatusCodes.Status403Forbidden, ForbiddenType, "Yetki yok"),
            NotFoundException notFound => (SecurityEventType.RecordNotFound, notFound.Permission, notFound.RecordId,
                StatusCodes.Status404NotFound, NotFoundType, "Bulunamadı"),
            _ => null,
        };
        if (access is not { } refusal || httpContext.Response.HasStarted)
        {
            return false;
        }

        try
        {
            var principal = httpContext.RequestServices.GetRequiredService<ICurrentPrincipal>();
            var recorder = httpContext.RequestServices.GetRequiredService<IAccessEventRecorder>();
            await recorder.RecordAsync(new AccessEvent(
                refusal.Type,
                clock.GetUtcNow(),
                AuthEndpoints.ClientIp(httpContext),
                principal.OrganizationId,
                principal.UserId,
                principal.Role,
                refusal.Permission,
                refusal.RecordId), cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogError(failure, "Erişim olayı yazılamadı; istek 503 ile reddedildi.");
            await AuthEndpoints.Problem(StatusCodes.Status503ServiceUnavailable, AuthEndpoints.UnavailableType,
                "Hizmet şu anda kullanılamıyor.").ExecuteAsync(httpContext);
            return true;
        }

        await AuthEndpoints.Problem(refusal.Status, refusal.ProblemType, refusal.Title).ExecuteAsync(httpContext);
        return true;
    }
}
