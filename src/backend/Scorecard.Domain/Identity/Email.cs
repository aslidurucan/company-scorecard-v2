namespace Scorecard.Domain.Identity;

/// <summary>
/// E-mail normalization (spec 0002, Req 1): system-wide unique, so case and surrounding spaces do not
/// change it. Lowering is culture-invariant: tr-TR would turn "I" into "ı" (docs/conventions.md, Turkish-I).
/// </summary>
public static class Email
{
    public static string Normalize(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant();
}
