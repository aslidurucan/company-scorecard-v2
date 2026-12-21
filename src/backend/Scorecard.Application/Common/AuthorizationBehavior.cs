using System.Collections.Concurrent;
using System.Reflection;
using Mediator;
using Scorecard.Domain.Identity;

namespace Scorecard.Application.Common;

/// <summary>
/// The single place roles are checked (spec 0003, Req 3–4; ADR-0004). Runs before every handler:
/// no access attribute → refused; the role lacks the permission → <see cref="ForbiddenException"/> and the
/// handler never runs (whether the record exists is not looked at). A <see cref="NotFoundException"/> from the
/// handler leaves with the function's permission, for the access event.
/// </summary>
public sealed class AuthorizationBehavior<TMessage, TResponse>(ICurrentPrincipal principal) : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
{
    public async ValueTask<TResponse> Handle(TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        var rule = AccessRules.For(message.GetType());
        if (rule.Anonymous)
        {
            return await next(message, cancellationToken);
        }

        var permission = rule.Permission!.Value;
        if (!RolePermissions.Allows(principal.Role, permission))
        {
            throw new ForbiddenException(permission, (message as ITargetsRecord)?.RecordId);
        }

        try
        {
            return await next(message, cancellationToken);
        }
        catch (NotFoundException notFound) when (notFound.Permission is null)
        {
            throw notFound.WithPermission(permission);
        }
    }
}

/// <summary>A request type's access attribute, read once per type.</summary>
public sealed record AccessRule(bool Anonymous, Permission? Permission);

public static class AccessRules
{
    private static readonly ConcurrentDictionary<Type, AccessRule> Cache = new();

    /// <summary>The type's rule; exactly one access attribute or <see cref="MissingAccessRuleException"/>.</summary>
    public static AccessRule For(Type requestType) => Cache.GetOrAdd(requestType, Read);

    private static AccessRule Read(Type requestType)
    {
        var anonymous = requestType.GetCustomAttribute<AnonymousRequestAttribute>() is not null;
        var required = requestType.GetCustomAttribute<RequiresPermissionAttribute>();
        return (anonymous, required) switch
        {
            (true, null) => new AccessRule(true, null),
            (false, { } attribute) => new AccessRule(false, attribute.Permission),
            _ => throw new MissingAccessRuleException(requestType),
        };
    }
}
