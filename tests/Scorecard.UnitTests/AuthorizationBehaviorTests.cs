using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Identity;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0003, Req 3–4 (AC-4, AC-5): the pipeline step every request passes.</summary>
public class AuthorizationBehaviorTests
{
    [Fact]
    public async Task NoAccessAttribute_IsRefused_HandlerNeverRuns()
    {
        var handler = new Handler<Unattributed>();

        await Should.ThrowAsync<MissingAccessRuleException>(() => Run(new Unattributed(), Role.Sahip, handler));

        handler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task BothAccessAttributes_AreRefused()
    {
        await Should.ThrowAsync<MissingAccessRuleException>(() => Run(new BothAttributes(), Role.Sahip, new Handler<BothAttributes>()));
    }

    [Theory]
    [InlineData(Role.Satis)]
    [InlineData(Role.Finans)]
    [InlineData(Role.Goruntuleyici)]
    public async Task RoleWithoutPermission_IsForbidden_BeforeTheHandler(Role role)
    {
        var handler = new Handler<UsersProbe>();

        var denied = await Should.ThrowAsync<ForbiddenException>(() => Run(new UsersProbe("any-id"), role, handler));

        handler.Calls.ShouldBe(0); // whether the record exists is never looked at (Req 4)
        denied.Permission.ShouldBe(Permission.UsersRead);
        denied.RecordId.ShouldBe("any-id");
    }

    [Fact]
    public async Task RoleWithPermission_RunsTheHandler()
    {
        var handler = new Handler<UsersProbe>();

        (await Run(new UsersProbe("x"), Role.Sahip, handler)).ShouldBe(42);

        handler.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Anonymous_RunsWithoutReadingThePrincipal()
    {
        var handler = new Handler<AnonymousProbe>();

        (await Run(new AnonymousProbe(), principal: new NoPrincipal(), handler: handler)).ShouldBe(42);

        handler.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task NotFound_LeavesWithTheFunctionsPermission()
    {
        var handler = new Handler<UsersProbe>(() => throw new NotFoundException("user", "abc"));

        var notFound = await Should.ThrowAsync<NotFoundException>(() => Run(new UsersProbe("abc"), Role.Sahip, handler));

        notFound.Permission.ShouldBe(Permission.UsersRead);
        notFound.RecordId.ShouldBe("abc");
        notFound.RecordType.ShouldBe("user");
    }

    private static Task<int> Run<T>(T message, Role role, Handler<T> handler)
        where T : IQuery<int> => Run(message, new FakePrincipal(role), handler);

    private static async Task<int> Run<T>(T message, ICurrentPrincipal principal, Handler<T> handler)
        where T : IQuery<int> =>
        await new AuthorizationBehavior<T, int>(principal).Handle(message, handler.Invoke, TestContext.Current.CancellationToken);

    public sealed record Unattributed : IQuery<int>;

    [AnonymousRequest]
    [RequiresPermission(Permission.UsersRead)]
    public sealed record BothAttributes : IQuery<int>;

    [AnonymousRequest]
    public sealed record AnonymousProbe : IQuery<int>;

    [RequiresPermission(Permission.UsersRead)]
    public sealed record UsersProbe(string Id) : IQuery<int>, ITargetsRecord
    {
        public string? RecordId => Id;
    }

    private sealed class Handler<T>(Func<int>? body = null)
    {
        public int Calls { get; private set; }

        public ValueTask<int> Invoke(T message, CancellationToken cancellationToken)
        {
            Calls++;
            return ValueTask.FromResult(body is null ? 42 : body());
        }
    }

    private sealed class FakePrincipal(Role role) : ICurrentPrincipal
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public Guid OrganizationId { get; } = Guid.NewGuid();

        public Role Role { get; } = role;

        public Guid SessionId { get; } = Guid.NewGuid();
    }

    private sealed class NoPrincipal : ICurrentPrincipal
    {
        public Guid UserId => throw new InvalidOperationException("no principal");

        public Guid OrganizationId => throw new InvalidOperationException("no principal");

        public Role Role => throw new InvalidOperationException("no principal");

        public Guid SessionId => throw new InvalidOperationException("no principal");
    }
}
