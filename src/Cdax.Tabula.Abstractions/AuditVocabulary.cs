namespace Cdax.Tabula;

/// <summary>What a call does when its audit kind is not in the registered vocabulary.</summary>
public enum UnknownKindMode
{
    /// <summary>Throw <see cref="UnknownAuditOperationException"/>. The default for production writes.</summary>
    Reject,

    /// <summary>Accept the call and report it as flagged, so a staged rollout can keep writing.</summary>
    Flag,
}

/// <summary>Outcome of checking an audit kind against the vocabulary.</summary>
/// <param name="Kind">The kind that was checked.</param>
/// <param name="IsKnown">True when the kind is registered.</param>
/// <param name="Flagged">True when the kind is unknown and the mode accepted it.</param>
public sealed record AuditKindCheck(string Kind, bool IsKnown, bool Flagged);

/// <summary>
/// A record of the vocabulary in force at one moment. A host writes it to its chain or to an export so a verifier can tell
/// which vocabulary produced the entries.
/// </summary>
/// <param name="RegistryHash">The registry hash at that moment.</param>
/// <param name="OperationCount">Number of registered operations.</param>
/// <param name="At">When the snapshot was taken.</param>
public sealed record AuditVocabularySnapshot(string RegistryHash, int OperationCount, DateTimeOffset At);
