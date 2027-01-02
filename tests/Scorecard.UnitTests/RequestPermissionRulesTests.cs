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

    /// <summary>
    /// Review round 1, L-3: Mediator streams have their own pipeline (IStreamPipelineBehavior) and would pass by
    /// AuthorizationBehavior. None may exist until that pipeline has the permission step too.
    /// </summary>
    [Fact]
    public void NoStreamRequests_TheyWouldBypassAuthorization()
    {
        typeof(GetScorecardQuery).Assembly.GetTypes()
            .Where(type => typeof(IStreamMessage).IsAssignableFrom(type))
            .Select(type => type.Name)
            .ShouldBeEmpty();
    }

    /// <summary>Spec 0012, CB-1: exactly these seven requests work without a session. Another one needs its own mini-spec.</summary>
    [Fact]
    public void AnonymousRequests_AreExactlyTheAllowlist() =>
        Requests.Where(type => AccessRules.For(type).Anonymous).Select(type => type.Name).Order(StringComparer.Ordinal).ShouldBe(
        [
            nameof(AcceptInvitationCommand), nameof(CompletePasswordResetCommand), nameof(LoginCommand), nameof(LogoutCommand),
            nameof(PreviewInvitationQuery), nameof(PreviewPasswordResetQuery), nameof(RefreshCommand),
        ]);
}
