using Scorecard.Application.Common;
using Scorecard.Application.Identity.Contracts;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0004, AC-6: who sees what, and who may be named as owner.</summary>
public class QuoteAccessTests
{
    private static readonly OrganizationMember Selim = new(Guid.NewGuid(), "Selim", Role.Sahip, true);
    private static readonly OrganizationMember Derya = new(Guid.NewGuid(), "Derya", Role.Satis, true);
    private static readonly OrganizationMember Mert = new(Guid.NewGuid(), "Mert", Role.Satis, true);
    private static readonly OrganizationMember Emre = new(Guid.NewGuid(), "Emre", Role.Finans, true);
    private static readonly OrganizationMember Gul = new(Guid.NewGuid(), "Gül", Role.Goruntuleyici, true);
    private static readonly OrganizationMember[] Everyone = [Selim, Derya, Mert, Emre, Gul];

    [Theory]
    [InlineData(Role.Sahip, true, true)]
    [InlineData(Role.Finans, true, false)]
    [InlineData(Role.Satis, false, true)]
    [InlineData(Role.Goruntuleyici, false, false)]
    [InlineData((Role)99, false, false)]
    public void Visibility_OnlySahipAndFinansSeeAll(Role role, bool seesAll, bool canWrite)
    {
        var access = As(new OrganizationMember(Guid.NewGuid(), "x", role, true));

        access.SeesAll.ShouldBe(seesAll);
        access.CanWrite.ShouldBe(canWrite);
    }

    [Fact]
    public void SelectableOwners_SahipChoosesSahipOrSatis_SatisOnlyItself()
    {
        As(Selim).SelectableOwners(Everyone).ShouldBe([Selim, Derya, Mert]);
        As(Derya).SelectableOwners(Everyone).ShouldBe([Derya]);
        As(Emre).SelectableOwners(Everyone).ShouldBeEmpty();
        As(Gul).SelectableOwners(Everyone).ShouldBeEmpty();
    }

    /// <summary>An owner whose role changed later still has quotes, so the filter still offers them (plan 0004, Risks 8).</summary>
    [Fact]
    public void FilterOwners_AreThoseWithAQuote_AndNoOneForSatis()
    {
        Guid[] owners = [Derya.Id, Emre.Id];

        As(Selim).FilterOwners(Everyone, owners).ShouldBe([Derya, Emre]);
        As(Emre).FilterOwners(Everyone, owners).ShouldBe([Derya, Emre]);
        As(Derya).FilterOwners(Everyone, owners).ShouldBeEmpty();
    }

    /// <summary>Spec 0009, AC-3: a disabled user can be given no quote, but the filter still finds theirs, marked.</summary>
    [Fact]
    public void DisabledUser_IsNotSelectable_ButStaysInTheFilter()
    {
        var gone = Mert with { IsActive = false };

        As(Selim).SelectableOwners([Selim, Derya, gone]).ShouldBe([Selim, Derya]);
        As(gone).SelectableOwners([gone]).ShouldBeEmpty();
        As(Selim).FilterOwners([Selim, Derya, gone], [gone.Id]).ShouldBe([gone]);
        (gone.Label, Derya.Label).ShouldBe(("Mert (devre dışı)", "Derya"));
    }

    private static QuoteAccess As(OrganizationMember member) => QuoteAccess.For(new Principal(member.Id, member.Role));

    private sealed record Principal(Guid UserId, Role Role) : ICurrentPrincipal
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();

        public Guid SessionId { get; } = Guid.NewGuid();
    }
}
