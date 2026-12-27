namespace Scorecard.Domain.Quotes;

/// <summary>How many quotes were won and lost, and their last revisions' amounts.</summary>
public sealed record QuoteOutcomes(int Won, decimal WonAmount, int Lost, decimal LostAmount);

/// <summary>
/// BR-5: won ÷ (won + lost), by count and by amount, in whole percent, half up. Abandoned quotes are in neither.
/// </summary>
/// <param name="ByCount">Null when nothing was won or lost.</param>
public sealed record WinRate(int? ByCount, int? ByAmount)
{
    public static WinRate Of(QuoteOutcomes outcomes) => new(
        Percent(outcomes.Won, outcomes.Lost), Percent(outcomes.WonAmount, outcomes.LostAmount));

    private static int? Percent(decimal won, decimal lost) =>
        won + lost == 0m ? null : (int)decimal.Round(100m * won / (won + lost), 0, MidpointRounding.AwayFromZero);
}
