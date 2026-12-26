using Scorecard.Domain.Customers;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0004, AC-4: one customer per title, by Turkish rules.</summary>
public class CustomerTests
{
    [Theory]
    [InlineData("İnci Gıda", "inci  gıda")]
    [InlineData("İnci Gıda", "  İNCİ\tGIDA ")]
    [InlineData("İnci Gıda", "I\u0307nci Gıda")] // İ written as I + combining dot
    [InlineData("IŞIK A.Ş.", "ışık a.ş.")]
    public void Normalize_CaseSpacesAndComposition_AreTheSameCustomer(string first, string second) =>
        Customer.Normalize(second).ShouldBe(Customer.Normalize(first));

    [Theory]
    [InlineData("Isı Sistem", "İsi Sistem")] // ı and i are different letters
    [InlineData("İnci Gıda", "İnciGıda")]
    public void Normalize_DifferentTitles_StayDifferent(string first, string second) =>
        Customer.Normalize(second).ShouldNotBe(Customer.Normalize(first));

    [Fact]
    public void Create_KeepsTheWritingAndSingleSpaces()
    {
        var customer = Customer.Create(Guid.NewGuid(), "  İnci   Gıda ");

        customer.Title.ShouldBe("İnci Gıda");
        customer.NormalizedTitle.ShouldBe("inci gıda");
        customer.Id.Version.ShouldBe(7);
    }
}
