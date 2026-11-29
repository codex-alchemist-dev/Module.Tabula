namespace Cdax.Tabula;

/// <summary>Whether an operation is written today or announced for a later version.</summary>
public enum OperationStatus
{
    /// <summary>The operation is written by the current version.</summary>
    Active,

    /// <summary>The operation is announced and will be written from <see cref="AuditOperation.PlannedUntilVersion"/> on.</summary>
    Planned,
}

/// <summary>
/// A registered audit operation. <see cref="Kind"/> is <c>module.noun.verb</c>, matching
/// <c>^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*){1,3}$</c>.
/// </summary>
/// <param name="Kind">The operation name, in <c>module.noun.verb</c> form.</param>
/// <param name="ModuleId">The module that registers the operation.</param>
/// <param name="Class">The audit class the operation's rows belong to.</param>
/// <param name="RequiredPayloadFields">Payload field names every entry of this kind must carry.</param>
/// <param name="Privileged">True when a review must see the operation. Such operations need a caller and a test.</param>
/// <param name="RetentionExempt">True when rows of this kind are never pruned, whatever their class.</param>
/// <param name="Status">Active or planned.</param>
/// <param name="PlannedUntilVersion">The version from which a planned operation is written. Required when planned.</param>
/// <param name="DocRef">A reference to the design text that defines the operation, for example "doc 32 section 8".</param>
public sealed record AuditOperation(
    string Kind,
    string ModuleId,
    AuditClass Class,
    IReadOnlyList<string> RequiredPayloadFields,
    bool Privileged,
    bool RetentionExempt,
    OperationStatus Status,
    string? PlannedUntilVersion,
    string DocRef);

/// <summary>A module's contribution to the audit vocabulary. Each module implements one and registers it at start-up.</summary>
public interface IAuditOperationSource
{
    /// <summary>The module id every operation from this source must carry.</summary>
    string ModuleId { get; }

    /// <summary>The operations this module registers.</summary>
    IEnumerable<AuditOperation> Operations { get; }
}

/// <summary>The frozen set of audit operations in force.</summary>
public interface IAuditOperationRegistry
{
    /// <summary>Every registered operation, sorted by kind.</summary>
    IReadOnlyList<AuditOperation> All { get; }

    /// <summary>Looks up an operation by kind. Returns false when the kind is not registered.</summary>
    /// <param name="kind">The operation kind to look up.</param>
    /// <param name="operation">The operation, when found; otherwise default.</param>
    bool TryGet(string kind, out AuditOperation operation);

    /// <summary>SHA-256 (lowercase hex) over the sorted operation descriptors.</summary>
    string RegistryHash { get; }
}
