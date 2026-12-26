using System.Globalization;
using System.Text;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Customers;

/// <summary>A company the organization gives quotes to: the title only (spec 0004, Req 3).</summary>
public sealed class Customer : ITenantOwned
{
    public const int TitleMaxLength = 200;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private Customer()
    {
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Unique within the organization: "İnci Gıda" and "inci  gıda" are one customer.</summary>
    public string NormalizedTitle { get; private set; } = string.Empty;

    /// <param name="title">Already checked: not blank, at most <see cref="TitleMaxLength"/> characters.</param>
    public static Customer Create(Guid organizationId, string title) => new()
    {
        Id = Guid.CreateVersion7(),
        OrganizationId = organizationId,
        Title = CollapseSpaces(title),
        NormalizedTitle = Normalize(title),
    };

    /// <summary>The only place titles are normalized; the search uses it too. NFC, single spaces, Turkish lower case.</summary>
    public static string Normalize(string title) => CollapseSpaces(title).ToLower(Turkish);

    private static string CollapseSpaces(string text) =>
        string.Join(' ', text.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
