using System.Text.RegularExpressions;

namespace Cdax.Tabula;

/// <summary>Why access was granted. Required on every grant.</summary>
public enum AccessGrantReason
{
    /// <summary>No reason was given. The default value, and always refused by <see cref="AccessGrantEvent.Validate"/>.</summary>
    Unspecified = 0,

    /// <summary>Help with a request from the data's owner.</summary>
    Support,

    /// <summary>Response to an incident.</summary>
    Incident,

    /// <summary>A legal obligation or request.</summary>
    Legal,

    /// <summary>Recovery of a failed or lost system.</summary>
    Recovery,

    /// <summary>Scheduled or emergency maintenance.</summary>
    Maintenance,

    /// <summary>A review, such as an audit of access.</summary>
    Review,

    /// <summary>An investigation into suspected misuse.</summary>
    Investigation,

    /// <summary>Any other reason. Prefer a specific tag when one fits.</summary>
    Other,
}

/// <summary>The life-cycle step an access-grant audit entry records.</summary>
public enum AccessGrantAction
{
    /// <summary>A grant was issued.</summary>
    Issued,

    /// <summary>A grant was used for one scope entry.</summary>
    Used,

    /// <summary>An access attempt was denied.</summary>
    Denied,

    /// <summary>A grant was revoked before it expired.</summary>
    Revoked,

    /// <summary>A grant reached its expiry.</summary>
    Expired,
}

/// <summary>
/// Reason-tagged access-grant event. Free-text reasons never enter audit; only <see cref="ReasonTag"/> and
/// <see cref="ReasonLabel"/> do. Principals are canonical text (<c>kind:id</c>).
/// </summary>
/// <param name="GrantId">Unique id of the grant.</param>
/// <param name="Grantor">Principal that authorised the grant.</param>
/// <param name="Grantee">Principal that receives access.</param>
/// <param name="Subject">Principal whose data or scope is affected, when personal; otherwise null.</param>
/// <param name="ScopeKind">Kind of scope the grant covers, for example <c>gc</c> or <c>logs</c>.</param>
/// <param name="ScopeId">Identifier of the scope within its kind.</param>
/// <param name="ReasonTag">Required reason category.</param>
/// <param name="ReasonLabel">Required slug, matching <c>^[a-z][a-z0-9_]{0,31}$</c>.</param>
/// <param name="ExpiresAt">When the grant ends. Must be in the future when the grant is issued.</param>
/// <param name="ApprovalId">Id of the approval that authorised the grant, when one was needed.</param>
public sealed partial record AccessGrantEvent(
    Guid GrantId,
    string Grantor,
    string Grantee,
    string? Subject,
    string ScopeKind,
    string ScopeId,
    AccessGrantReason ReasonTag,
    string ReasonLabel,
    DateTimeOffset ExpiresAt,
    Guid? ApprovalId)
{
    /// <summary>Operation kinds the event family registers: all Security, Privileged and RetentionExempt.</summary>
    public static IReadOnlyList<string> OperationKinds { get; } =
        ["access_grant.issued", "access_grant.used", "access_grant.denied", "access_grant.revoked", "access_grant.expired"];

    /// <summary>Returns the operation kind for a life-cycle step.</summary>
    /// <param name="action">The life-cycle step.</param>
    public static string KindOf(AccessGrantAction action) => action switch
    {
        AccessGrantAction.Issued => "access_grant.issued",
        AccessGrantAction.Used => "access_grant.used",
        AccessGrantAction.Denied => "access_grant.denied",
        AccessGrantAction.Revoked => "access_grant.revoked",
        AccessGrantAction.Expired => "access_grant.expired",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown access-grant action."),
    };

    /// <summary>Throws when the event could not be a real grant: no reason, no future expiry, or blank parties.</summary>
    /// <param name="now">The instant the grant is checked against. <see cref="ExpiresAt"/> must be later than this.</param>
    /// <exception cref="ArgumentException">The event breaks one of the grant rules.</exception>
    public void Validate(DateTimeOffset now)
    {
        if (ReasonTag == AccessGrantReason.Unspecified || !Enum.IsDefined(ReasonTag))
        {
            throw new ArgumentException("A grant needs a defined reason tag; Unspecified is not a reason.");
        }

        if (string.IsNullOrWhiteSpace(Grantor) || string.IsNullOrWhiteSpace(Grantee) ||
            string.IsNullOrWhiteSpace(ScopeKind) || string.IsNullOrWhiteSpace(ScopeId))
        {
            throw new ArgumentException("Grantor, grantee and scope are required.");
        }

        if (ReasonLabel is null || !LabelPattern().IsMatch(ReasonLabel))
        {
            throw new ArgumentException("Reason label must be a slug matching ^[a-z][a-z0-9_]{0,31}$.");
        }

        if (ExpiresAt <= now)
        {
            throw new ArgumentException("A grant needs an expiry in the future.");
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();
}
