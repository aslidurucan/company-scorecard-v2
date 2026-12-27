namespace Scorecard.Domain.Quotes;

/// <summary>Why a quote was lost (BR-4).</summary>
public enum LossReason
{
    Fiyat,
    Rakip,
    Zamanlama,
    Diger,
}

public static class LossReasons
{
    /// <summary>The ASCII code stored in the database and carried by the API.</summary>
    public static string Code(this LossReason reason) => reason switch
    {
        LossReason.Fiyat => "FIYAT",
        LossReason.Rakip => "RAKIP",
        LossReason.Zamanlama => "ZAMANLAMA",
        LossReason.Diger => "DIGER",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
    };

    public static bool TryParse(string? code, out LossReason reason)
    {
        foreach (var candidate in Enum.GetValues<LossReason>())
        {
            if (string.Equals(candidate.Code(), code, StringComparison.Ordinal))
            {
                reason = candidate;
                return true;
            }
        }

        reason = default;
        return false;
    }
}
