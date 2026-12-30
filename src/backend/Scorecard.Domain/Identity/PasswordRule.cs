using Scorecard.Domain.Common;

namespace Scorecard.Domain.Identity;

/// <summary>What a new password must be (spec 0008, Req 3): 12 to 128 characters, taken as typed, spaces included.</summary>
public static class PasswordRule
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    /// <summary>Why it is refused (<see cref="FieldReason"/>), or null when it is good.</summary>
    public static string? Check(string? password) => password switch
    {
        null or "" => FieldReason.Required,
        { Length: < MinLength } => FieldReason.TooShort,
        { Length: > MaxLength } => FieldReason.TooLong,
        _ => null,
    };
}
