namespace Scorecard.Domain.Jobs;

/// <summary>BR-8; only the first one is reached until the spec that completes and cancels jobs.</summary>
public enum JobStatus
{
    Aktif,
}

/// <summary>BR-11; collecting a line comes with its own spec.</summary>
public enum RevenueLineStatus
{
    Bekliyor,
}

/// <summary>How the contract amount was spread over months (BR-9).</summary>
public enum Distribution
{
    TekSeferlik,
    EsitTaksit,
    Elle,
}

/// <summary>The ASCII codes stored in the database and carried by the API.</summary>
public static class JobCodes
{
    public static string Code(this JobStatus status) => status switch
    {
        JobStatus.Aktif => "AKTIF",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string Code(this RevenueLineStatus status) => status switch
    {
        RevenueLineStatus.Bekliyor => "BEKLIYOR",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string Code(this Distribution distribution) => distribution switch
    {
        Distribution.TekSeferlik => "TEK_SEFERLIK",
        Distribution.EsitTaksit => "ESIT_TAKSIT",
        Distribution.Elle => "ELLE",
        _ => throw new ArgumentOutOfRangeException(nameof(distribution), distribution, null),
    };

    public static bool TryParse(string? code, out JobStatus status) => TryParse(code, Code, out status);

    public static bool TryParse(string? code, out RevenueLineStatus status) => TryParse(code, Code, out status);

    public static bool TryParse(string? code, out Distribution distribution) => TryParse(code, Code, out distribution);

    private static bool TryParse<T>(string? code, Func<T, string> codeOf, out T value)
        where T : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (string.Equals(codeOf(candidate), code, StringComparison.Ordinal))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }
}
