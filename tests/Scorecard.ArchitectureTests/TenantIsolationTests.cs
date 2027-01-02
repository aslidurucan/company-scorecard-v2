using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Loader;
using Microsoft.EntityFrameworkCore;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure.Identity;
using Scorecard.Infrastructure.Persistence;
using Assembly = System.Reflection.Assembly;

namespace Scorecard.ArchitectureTests;

/// <summary>
/// FD-6 (docs/architecture.md; spec 0003, AC-6; ADR-0004): every way around the organization filter stays in
/// Tenancy &amp; Identity. Each rule also proves it sees something (a positive control), so it never passes empty.
/// </summary>
public class TenantIsolationTests
{
    private const string Identity = "Scorecard.Infrastructure.Identity";
    private const string Health = "Scorecard.Infrastructure.Health";

    private static readonly Assembly[] Assemblies =
    [
        typeof(ITenantOwned).Assembly,
        typeof(Scorecard.Application.Common.ITenantContext).Assembly,
        typeof(ScorecardDbContext).Assembly,
        typeof(Scorecard.Api.HealthProbe).Assembly,
    ];

    private static readonly Architecture Architecture = new ArchLoader().LoadAssemblies(Assemblies).Build();

    /// <summary>EF methods that skip the filter or write without the change tracker's guard.</summary>
    private static readonly string[] BypassMethods =
    [
        "IgnoreQueryFilters", "FromSql", "ExecuteSql", "SqlQuery", "ExecuteUpdate", "ExecuteDelete", "GetDbConnection",
    ];

    private static IEnumerable<IType> OwnTypes =>
        Architecture.Types.Where(type => type.FullName.StartsWith("Scorecard.", StringComparison.Ordinal));

    private static IEnumerable<(IType Caller, IMember Target)> Calls =>
        OwnTypes.SelectMany(type => type.Dependencies.OfType<MethodCallDependency>().Select(call => (Caller: type, Target: (IMember)call.TargetMember)));

    private static bool InIdentity(IType type) => type.Namespace.FullName == Identity;

    [Fact]
    public void FilterBypassingEfMethods_AreCalledOnlyInIdentity()
    {
        var bypassCalls = Calls
            .Where(call => BypassMethods.Any(name => call.Target.Name.StartsWith(name, StringComparison.Ordinal))
                && call.Target.DeclaringType.Namespace.FullName.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
            .ToList();

        bypassCalls.ShouldContainCaller("Scorecard.Infrastructure.Identity.UserDirectory"); // positive control
        Offenders(bypassCalls, call => InIdentity(call.Caller)).ShouldBeEmpty();
    }

    [Fact]
    public void SystemScope_IsOpenedOnlyInIdentity()
    {
        var opens = Calls
            .Where(call => call.Target.DeclaringType.FullName == typeof(TenantSystemScope).FullName
                && call.Target.Name.StartsWith(nameof(TenantSystemScope.Begin), StringComparison.Ordinal))
            .ToList();

        opens.ShouldContainCaller("Scorecard.Infrastructure.Identity.DevelopmentSeeder"); // positive control
        Offenders(opens, call => InIdentity(call.Caller)).ShouldBeEmpty();
    }

    /// <summary>Raw ADO.NET never sees the filter: Identity, Health and the DI registration only (plan 0003, round 3 L-1).</summary>
    [Fact]
    public void RawAdoNet_IsUsedOnlyInIdentityHealthAndRegistration()
    {
        var raw = OwnTypes
            .SelectMany(type => type.Dependencies.Select(dependency => (Caller: type, dependency.Target)))
            .Where(dependency => IsRawAdoNet(dependency.Target))
            .ToList();

        raw.Select(d => d.Caller.FullName).ShouldContain("Scorecard.Infrastructure.Health.PostgresHealthCheck"); // positive control
        raw.Where(d => !(InIdentity(d.Caller)
                || d.Caller.Namespace.FullName == Health
                || d.Caller.FullName == typeof(Scorecard.Infrastructure.DependencyInjection).FullName))
            .Select(d => $"{d.Caller.FullName} → {d.Target.FullName}")
            .Distinct()
            .ShouldBeEmpty();
    }

    /// <summary>
    /// Spec 0008, AC-1 (ADR-0005) and spec 0011, Req 2 (ADR-0007): no endpoint or handler can open an organization or make
    /// an only owner's password link; only the operator's command does.
    /// </summary>
    [Theory]
    [InlineData("Scorecard.Application.Identity.OrganizationOpening")]
    [InlineData("Scorecard.Application.Identity.OwnerPasswordReset")]
    public void OperatorsWork_IsCalledOnlyByTheOperatorCommand(string opening)
    {
        const string command = "Scorecard.Api.Operations.OperatorCommand";
        var users = OwnTypes
            .Where(type => !type.FullName.StartsWith(opening, StringComparison.Ordinal))
            .Where(type => type.Dependencies.Any(dependency => dependency.Target.FullName == opening))
            .Select(type => type.FullName)
            .ToList();

        Assert.Contains(users, user => user.StartsWith(command, StringComparison.Ordinal)); // positive control
        users.Where(user => !user.StartsWith(command, StringComparison.Ordinal)).ShouldBeEmpty();
    }

    /// <summary>Every entity is organization-owned — filtered, with OrganizationId a concurrency token — or listed here.</summary>
    [Fact]
    public void EveryEntity_IsTenantOwnedOrAllowlisted()
    {
        string[] allowlist = ["Organization", "Session", "RefreshTokenRow", "EventLogRow"];
        using var context = new ScorecardDbContext(
            new DbContextOptionsBuilder<ScorecardDbContext>().UseNpgsql("Host=not-opened").Options,
            new NoTenantContext(),
            new TenantSystemScope());

        var entities = context.Model.GetEntityTypes().ToList();
        Assert.NotEmpty(entities);
        foreach (var entity in entities)
        {
            if (allowlist.Contains(entity.ClrType.Name))
            {
                continue;
            }

            Assert.True(typeof(ITenantOwned).IsAssignableFrom(entity.ClrType), $"{entity.ClrType.Name} is neither ITenantOwned nor allowlisted");
            Assert.NotEmpty(entity.GetDeclaredQueryFilters());
            Assert.True(entity.FindProperty(nameof(ITenantOwned.OrganizationId))!.IsConcurrencyToken, $"{entity.ClrType.Name}.OrganizationId is no concurrency token");
        }

        Assert.Contains(entities, entity => entity.ClrType == typeof(Scorecard.Domain.Identity.User)); // the first ITenantOwned entity
    }

    private static bool IsRawAdoNet(IType target)
    {
        var ns = target.Namespace.FullName;
        if (ns == "Npgsql")
        {
            return !target.Name.EndsWith("Exception", StringComparison.Ordinal);
        }

        return ns == "System.Data.Common" && target.Name is "DbConnection" or "DbCommand" or "DbBatch" or "DbDataSource";
    }

    private static List<string> Offenders(IEnumerable<(IType Caller, IMember Target)> calls, Func<(IType Caller, IMember Target), bool> allowed) =>
        [.. calls.Where(call => !allowed(call)).Select(call => $"{call.Caller.FullName} → {call.Target.FullName}").Distinct()];
}

internal static class CallAssertions
{
    public static void ShouldContainCaller(this IEnumerable<(IType Caller, IMember Target)> calls, string callerFullName) =>
        Assert.Contains(calls, call => call.Caller.FullName == callerFullName);

    public static void ShouldBeEmpty(this IEnumerable<string> offenders) => Assert.Empty(offenders);

    public static void ShouldContain(this IEnumerable<string> values, string expected) => Assert.Contains(expected, values);
}
