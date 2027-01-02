namespace Scorecard.Domain.Common;

public enum ErrorKind
{
    /// <summary>One or more fields are refused: <see cref="Error.Fields"/> says which and why.</summary>
    Validation,

    /// <summary>The record's state does not allow the operation (BR-2, BR-3).</summary>
    InvalidState,

    /// <summary>The record changed since the caller read it.</summary>
    Conflict,

    /// <summary>The caller is no longer an active owner: another owner's change closed the session meanwhile (spec 0009, Req 3).</summary>
    SessionEnded,
}

/// <summary>An expected business failure (docs/conventions.md, Error handling): never thrown.</summary>
/// <param name="Fields">Field name → reason code (<see cref="FieldReason"/>); empty unless <see cref="ErrorKind.Validation"/>.</param>
public sealed record Error(ErrorKind Kind, IReadOnlyDictionary<string, string> Fields)
{
    public static Error InvalidState { get; } = new(ErrorKind.InvalidState, new Dictionary<string, string>());

    public static Error Conflict { get; } = new(ErrorKind.Conflict, new Dictionary<string, string>());

    public static Error SessionEnded { get; } = new(ErrorKind.SessionEnded, new Dictionary<string, string>());
}

/// <summary>Why a field was refused; the client turns the code into text.</summary>
public static class FieldReason
{
    public const string Required = "required";
    public const string TooLong = "too-long";
    public const string Invalid = "invalid";
    public const string OutOfRange = "out-of-range";
    public const string Past = "past";
    public const string Unknown = "unknown";

    /// <summary>The amount cannot be split that many times: some installment, usually the last, would be below 0,01.</summary>
    public const string TooSmall = "too-small";
    public const string TooMany = "too-many";
    public const string Duplicate = "duplicate";

    /// <summary>The plan's lines add up to less, or more, than the contract amount.</summary>
    public const string Short = "short";
    public const string Over = "over";

    /// <summary>Spec 0008: the e-mail is already a user (in this organization, or anywhere for the operator), or has a pending invitation here.</summary>
    public const string AlreadyMember = "already-member";
    public const string AlreadyInvited = "already-invited";
    public const string TooShort = "too-short";
}

/// <summary>Collects every refused field, so the user sees all of them at once.</summary>
public sealed class FieldErrors
{
    private readonly Dictionary<string, string> fields = new(StringComparer.Ordinal);

    public bool Any => fields.Count > 0;

    public void Add(string field, string reason) => fields.TryAdd(field, reason);

    public Error ToError() => new(ErrorKind.Validation, new Dictionary<string, string>(fields, StringComparer.Ordinal));

    /// <summary>
    /// The trimmed text, or null when it is blank or refused. Blank is refused only when <paramref name="required"/>.
    /// NUL cannot be stored by PostgreSQL, so it is refused here rather than failing there.
    /// </summary>
    public string? Text(string field, string? value, int maxLength, bool required)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (required)
            {
                Add(field, FieldReason.Required);
            }

            return null;
        }

        if (text.Contains('\0', StringComparison.Ordinal))
        {
            Add(field, FieldReason.Invalid);
            return null;
        }

        if (text.Length > maxLength)
        {
            Add(field, FieldReason.TooLong);
            return null;
        }

        return text;
    }
}

/// <summary>A value or an expected failure.</summary>
public sealed class Result<T>
{
    private readonly T? value;

    private Result(T? value, Error? error)
    {
        this.value = value;
        Error = error;
    }

    public Error? Error { get; }

    public bool IsSuccess => Error is null;

    public T Value => IsSuccess ? value! : throw new InvalidOperationException("A failed result has no value.");

    public static implicit operator Result<T>(T value) => new(value, null);

    public static implicit operator Result<T>(Error error) => new(default, error);
}
