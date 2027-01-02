using Scorecard.Api.Auth;
using Scorecard.Domain.Common;

namespace Scorecard.Api.Access;

/// <summary>Expected business failures as ProblemDetails (docs/conventions.md, Error handling).</summary>
public static class ResultResponses
{
    public const string ValidationType = "urn:scorecard:validation";
    public const string StaleType = "urn:scorecard:quotes:stale";
    public const string InvalidStateType = "urn:scorecard:quotes:invalid-state";

    /// <param name="staleType">The conflict's type for this kind of record.</param>
    /// <param name="invalidStateType">The same for a state that does not allow the operation.</param>
    public static IResult ToResponse<T>(
        this Result<T> result, Func<T, IResult> success, string staleType = StaleType, string invalidStateType = InvalidStateType) =>
        result.Error is not { } error
            ? success(result.Value)
            : error.Kind switch
            {
                ErrorKind.Validation => Problem(StatusCodes.Status400BadRequest, ValidationType, "Alanlar geçersiz", error.Fields),
                ErrorKind.Conflict => Problem(StatusCodes.Status409Conflict, staleType, "Kayıt bu arada değişti"),
                ErrorKind.InvalidState => Problem(StatusCodes.Status409Conflict, invalidStateType, "Bu durumda yapılamaz"),
                ErrorKind.SessionEnded => AuthEndpoints.Unauthorized(),
                _ => throw new InvalidOperationException($"No response for {error.Kind}."),
            };

    private static IResult Problem(int status, string type, string title, IReadOnlyDictionary<string, string>? errors = null) =>
        errors is null
            ? Results.Json(new { type, title, status }, statusCode: status, contentType: "application/problem+json")
            : Results.Json(new { type, title, status, errors }, statusCode: status, contentType: "application/problem+json");
}
