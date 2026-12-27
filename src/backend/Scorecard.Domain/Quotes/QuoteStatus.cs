namespace Scorecard.Domain.Quotes;

/// <summary>The states of BR-2: three open ones, then three final ones that nothing leaves.</summary>
public enum QuoteStatus
{
    Taslak,
    Gonderildi,
    Revizyonda,
    Kazanildi,
    Kaybedildi,
    Vazgecildi,
}

public static class QuoteStatuses
{
    /// <summary>The open pipeline.</summary>
    public static IReadOnlyList<QuoteStatus> Open { get; } = [QuoteStatus.Taslak, QuoteStatus.Gonderildi, QuoteStatus.Revizyonda];

    public static IReadOnlyList<QuoteStatus> Closed { get; } = [QuoteStatus.Kazanildi, QuoteStatus.Kaybedildi, QuoteStatus.Vazgecildi];

    /// <summary>The ASCII code stored in the database and carried by the API.</summary>
    public static string Code(this QuoteStatus status) => status switch
    {
        QuoteStatus.Taslak => "TASLAK",
        QuoteStatus.Gonderildi => "GONDERILDI",
        QuoteStatus.Revizyonda => "REVIZYONDA",
        QuoteStatus.Kazanildi => "KAZANILDI",
        QuoteStatus.Kaybedildi => "KAYBEDILDI",
        QuoteStatus.Vazgecildi => "VAZGECILDI",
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
