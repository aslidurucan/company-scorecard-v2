using Scorecard.Domain.Identity;

namespace Scorecard.Application.Common;

/// <summary>
/// The request needs <see cref="Permission"/> (spec 0003, Req 3). Every request type carries exactly one
/// access attribute: this or <see cref="AnonymousRequestAttribute"/>; one with neither is refused.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresPermissionAttribute(Permission permission) : Attribute
{
    public Permission Permission { get; } = permission;
}

/// <summary>
/// Needs no session: sign-in, refresh and logout (spec 0002; they authenticate themselves), previewing and accepting an
/// invitation (spec 0008, allowed by name in spec 0010; the link authenticates them). Spec 0011 adds previewing and
/// completing a password reset (allowed by name in spec 0012; their link authenticates them). Nothing else.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AnonymousRequestAttribute : Attribute;

/// <summary>A request for one record: its id as the client sent it, for the access event (Req 5).</summary>
public interface ITargetsRecord
{
    string? RecordId { get; }
}

/// <summary>Function-level denial (Req 4): the role lacks the permission. Says nothing about the record.</summary>
public sealed class ForbiddenException(Permission permission, string? recordId)
    : Exception("The role has no permission for this function.")
{
    public Permission Permission { get; } = permission;

    public string? RecordId { get; } = recordId;
}

/// <summary>
/// The record is not in the session's organization: another organization's, missing or malformed — one
/// answer for all (Req 2). <see cref="Permission"/> is the function asked for; the pipeline fills it in.
/// </summary>
public sealed class NotFoundException(string recordType, string? recordId, Permission? permission = null)
    : Exception("The record was not found.")
{
    public string RecordType { get; } = recordType;

    public string? RecordId { get; } = recordId;

    public Permission? Permission { get; } = permission;

    public NotFoundException WithPermission(Permission value) => new(RecordType, RecordId, value);
}

/// <summary>A business record was read or written with no organization context: a programming error (Req 1).</summary>
public sealed class TenantContextMissingException(Exception? inner = null)
    : Exception("No organization context: business records are read and written only within a session's organization.", inner);

/// <summary>A request type without an access attribute reached the pipeline: refused (fail closed; Req 3).</summary>
public sealed class MissingAccessRuleException(Type requestType)
    : Exception($"{requestType.Name} has no access attribute; every request needs [RequiresPermission] or [AnonymousRequest].");
