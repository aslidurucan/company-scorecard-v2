namespace Scorecard.Domain.Identity;

/// <summary>
/// E-mail normalization (spec 0002, Req 1): system-wide unique, so case and surrounding spaces do not
/// change it. Lowering is culture-invariant: tr-TR would turn "I" into "ı" (docs/conventions.md, Turkish-I).
/// </summary>
public static class Email
{
    /// <summary>The longest address that can receive mail (RFC 5321).</summary>
    public const int MaxLength = 254;

    public static string Normalize(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>
    /// The shape of a normalized address (spec 0008, Req 2): one @ with something on both sides, no space or control
    /// character. Whether it receives mail is not checked: the owner passes the link on.
    /// </summary>
    public static bool IsValid(string normalized)
    {
        var at = normalized.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at < normalized.Length - 1
            && at == normalized.LastIndexOf('@')
            && normalized.Length <= MaxLength
            && !normalized.Any(character => char.IsWhiteSpace(character) || char.IsControl(character));
    }
}
