using Mediator;
using Scorecard.Application.Common;
using Scorecard.Application.Identity;
using Scorecard.Application.Scorecard;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0003, AC-5: every request type in Application carries exactly one access attribute.</summary>
public class RequestPermissionRulesTests
{
    private static readonly Type[] Requests =
    [
        .. typeof(GetScorecardQuery).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IMessage).IsAssignableFrom(type)),
    ];

    [Fact]
    public void ThereAreRequests()
    {
        Requests.ShouldContain(typeof(GetScorecardQuery));
        Requests.ShouldContain(typeof(ListUsersQuery));
    }

    [Fact]
    public void EveryRequest_HasExactlyOneAccessAttribute()
    {
        var missing = Requests.Where(type =>
        {
            try
            {
                AccessRules.For(type);
                return false;
            }
            catch (MissingAccessRuleException)
            {
                return true;
            }
        }).Select(type => type.Name);

        missing.ShouldBeEmpty();
    }

    [Fact]
    public void OnlySignInRefreshAndLogout_AreAnonymous()
    {
        Requests.Where(type => AccessRules.For(type).Anonymous).Select(type => type.Name).Order(StringComparer.Ordinal)
            .ShouldBe([nameof(LoginCommand), nameof(LogoutCommand), nameof(RefreshCommand)]);
    }
}
