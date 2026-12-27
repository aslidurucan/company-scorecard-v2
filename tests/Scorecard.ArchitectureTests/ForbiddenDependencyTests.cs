using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using Assembly = System.Reflection.Assembly;

namespace Scorecard.ArchitectureTests;

/// <summary>docs/architecture.md, Forbidden dependencies 1 and 2 (spec 0001, AC-10).</summary>
public class ForbiddenDependencyTests
{
    private static readonly Assembly DomainAssembly = typeof(Scorecard.Domain.Common.Quarter).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(Scorecard.Application.Scorecard.GetScorecardQuery).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(Scorecard.Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly ApiAssembly = typeof(Scorecard.Api.HealthProbe).Assembly;

    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(DomainAssembly, ApplicationAssembly, InfrastructureAssembly, ApiAssembly)
        .Build();

    /// <summary>FD-1: no EF Core, ASP.NET Core, Redis, Npgsql or Mediator in Domain.</summary>
    [Fact]
    public void Domain_HasNoFrameworkDependencies()
    {
        Types().That().ResideInAssembly(DomainAssembly)
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching(
                @"^(Microsoft\.EntityFrameworkCore|Microsoft\.AspNetCore|StackExchange\.Redis|Npgsql|Mediator)(\..*)?$"))
            .Check(Architecture);

        // Belt and braces: a package reference shows up as an assembly reference even when ArchUnitNET
        // sees no type of it in the loaded architecture.
        var forbidden = new[] { "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "StackExchange.Redis", "Npgsql", "Mediator" };
        var offending = DomainAssembly.GetReferencedAssemblies()
            .Where(reference => forbidden.Any(prefix => reference.Name!.StartsWith(prefix, StringComparison.Ordinal)))
            .Select(reference => reference.Name)
            .ToList();
        Assert.Empty(offending);
    }

    /// <summary>FD-2: Application never depends on Infrastructure or Api.</summary>
    [Fact]
    public void Application_DoesNotDependOnOuterLayers()
    {
        Types().That().ResideInAssembly(ApplicationAssembly)
            .Should().NotDependOnAny(Types().That().ResideInAssembly(InfrastructureAssembly).Or().ResideInAssembly(ApiAssembly))
            .Check(Architecture);
    }

    /// <summary>
    /// FD-3 (spec 0004, 0006): Quotes, Jobs, Customers and Identity use only each other's Contracts. Role, Permission and the
    /// matrix are the shared access language. Persistence maps every module, so it is not one of them.
    /// </summary>
    [Fact]
    public void Modules_UseOnlyEachOthersContracts()
    {
        string[] modules = ["Quotes", "Jobs", "Customers", "Identity"];
        string[] shared = ["Role", "Roles", "Permission", "Permissions", "RolePermissions"];
        var crossings = Architecture.Types
            .Where(type => modules.Contains(ModuleOf(type)))
            .SelectMany(type => type.Dependencies.Select(dependency => (From: type, To: dependency.Target)))
            .Where(pair => modules.Contains(ModuleOf(pair.To)) && ModuleOf(pair.To) != ModuleOf(pair.From))
            .ToList();

        // Positive control: the rule sees the modules talking through a contract.
        Assert.Contains(crossings, pair => pair.From.Name == "ListQuotesHandler" && pair.To.Name == "ICustomerCatalog");
        Assert.Contains(crossings, pair => pair.From.Name == "OpenJobOnQuoteWon" && pair.To.Name == "IQuoteWonHandler");
        Assert.Contains(crossings, pair => pair.From.Name == "WinQuoteHandler" && pair.To.Name == "IRevenuePlanner");
        Assert.Empty(crossings
            .Where(pair => !pair.To.Namespace.FullName.EndsWith(".Contracts", StringComparison.Ordinal) && !shared.Contains(pair.To.Name))
            .Select(pair => $"{pair.From.FullName} → {pair.To.FullName}")
            .Distinct());
    }

    /// <summary>Scorecard.&lt;Layer&gt;.&lt;Module&gt;… → the module; the Domain layer's shared vocabulary included.</summary>
    private static string? ModuleOf(IType type)
    {
        var parts = type.Namespace.FullName.Split('.');
        return parts.Length >= 3 && parts[0] == "Scorecard" ? parts[2] : null;
    }
}
