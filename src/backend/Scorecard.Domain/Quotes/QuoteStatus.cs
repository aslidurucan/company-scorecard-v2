namespace Scorecard.Domain.Quotes;

/// <summary>The open states of BR-2; the three final ones come with the spec that closes quotes.</summary>
public enum QuoteStatus
{
    Taslak,
    Gonderildi,
    Revizyonda,
}

public static class QuoteStatuses
{
    /// <summary>The ASCII code stored in the database and carried by the API.</summary>
    public static string Code(this QuoteStatus status) => status switch
    {
        QuoteStatus.Taslak => "TASLAK",
        QuoteStatus.Gonderildi => "GONDERILDI",
        QuoteStatus.Revizyonda => "REVIZYONDA",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static bool TryParse(string? code, out QuoteStatus status)
    {
        foreach (var candidate in Enum.GetValues<QuoteStatus>())
        {
            if (string.Equals(candidate.Code(), code, StringComparison.Ordinal))
            {
                status = candidate;
                return true;
            }
        }

        status = default;
        return false;
    }
}
