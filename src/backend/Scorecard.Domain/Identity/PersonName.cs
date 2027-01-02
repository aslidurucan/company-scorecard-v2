using Scorecard.Domain.Common;

namespace Scorecard.Domain.Identity;

/// <summary>A person's or an organization's name (spec 0008, Req 2): 1 to 200 characters once the surrounding spaces are gone.</summary>
public static class PersonName
{
    public const int MaxLength = 200;

    public static string? Read(string field, string? value, FieldErrors errors) =>
        errors.Text(field, value, MaxLength, required: true);
}
