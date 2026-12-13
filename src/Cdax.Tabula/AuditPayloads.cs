namespace Cdax.Tabula;

/// <summary>
/// Checks an audit entry against the registered vocabulary, and builds the canonical payload for an access-grant entry.
/// </summary>
public static class AuditPayloads
{
    /// <summary>Throws when the kind is unknown or the payload lacks a field the operation requires.</summary>
    /// <param name="registry">The registered vocabulary.</param>
    /// <param name="kind">The operation kind of the entry.</param>
    /// <param name="presentFields">Names of the payload fields the entry carries.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="UnknownAuditOperationException">The kind is not registered.</exception>
    /// <exception cref="MissingAuditPayloadFieldException">A required field is absent.</exception>
    public static void Require(IAuditOperationRegistry registry, string kind, IEnumerable<string> presentFields)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(presentFields);

        if (!registry.TryGet(kind, out AuditOperation operation))
        {
            throw new UnknownAuditOperationException(kind);
        }

        HashSet<string> present = new(presentFields, StringComparer.Ordinal);
        foreach (string field in operation.RequiredPayloadFields)
        {
            if (!present.Contains(field))
            {
                throw new MissingAuditPayloadFieldException(kind, field);
            }
        }
    }

    /// <summary>
    /// Checks an audit kind against the vocabulary. In <see cref="UnknownKindMode.Reject"/> an unknown kind throws; in
    /// <see cref="UnknownKindMode.Flag"/> it returns a flagged result and the caller may still write the entry.
    /// </summary>
    /// <param name="registry">The registered vocabulary.</param>
    /// <param name="kind">The operation kind to check.</param>
    /// <param name="mode">What to do with an unknown kind.</param>
    /// <exception cref="UnknownAuditOperationException">The kind is unknown and the mode is Reject.</exception>
    public static AuditKindCheck CheckKind(IAuditOperationRegistry registry, string kind, UnknownKindMode mode)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(kind);

        if (registry.TryGet(kind, out _))
        {
            return new AuditKindCheck(kind, IsKnown: true, Flagged: false);
        }

        if (mode == UnknownKindMode.Reject)
        {
            throw new UnknownAuditOperationException(kind);
        }

        return new AuditKindCheck(kind, IsKnown: false, Flagged: true);
    }

    /// <summary>
    /// Builds the canonical payload for an access-grant entry. Only the reason tag and label enter audit, never free text.
    /// Keys are sorted, so the same grant always yields the same text.
    /// </summary>
    /// <param name="grant">The grant the entry records.</param>
    /// <param name="action">The life-cycle step.</param>
    /// <param name="now">The instant the entry is written, used to check the grant.</param>
    /// <exception cref="ArgumentException">The grant breaks one of the grant rules.</exception>
    public static string AccessGrantPayload(AccessGrantEvent grant, AccessGrantAction action, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(grant);
        grant.Validate(now);

        SortedDictionary<string, string> fields = new(StringComparer.Ordinal)
        {
            ["action"] = action.ToString().ToLowerInvariant(),
            ["grant_id"] = grant.GrantId.ToString("D"),
            ["reason_label"] = grant.ReasonLabel,
            ["reason_tag"] = grant.ReasonTag.ToString().ToLowerInvariant(),
            ["scope_kind"] = grant.ScopeKind,
        };

        return string.Join(';', fields.Select(pair => $"{pair.Key}={pair.Value}"));
    }
}
