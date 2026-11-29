namespace Cdax.Tabula;

/// <summary>
/// Audit class a retention rule applies to. Retention is per class because only some rows may ever be pruned.
/// </summary>
public enum AuditClass
{
    /// <summary>Sign-ins, grants, approvals and other security-relevant events. Never pruned.</summary>
    Security,

    /// <summary>Administrative changes such as role and setting changes. Never pruned.</summary>
    Admin,

    /// <summary>Per-object write records. Prunable when a window is set.</summary>
    DataWrite,

    /// <summary>Per-object read records. Prunable when a window is set.</summary>
    DataRead,

    /// <summary>Records the host writes about itself, such as start-up and retention runs. Never pruned.</summary>
    System,
}

/// <summary>How long a class is kept.</summary>
public enum RetentionMode
{
    /// <summary>Kept forever. The default.</summary>
    Indefinite,

    /// <summary>Kept for <see cref="AuditRetentionRule.Days"/> days.</summary>
    Fixed,
}

/// <summary>
/// Retention for one class. <see cref="Days"/> is set exactly when <see cref="Mode"/> is <see cref="RetentionMode.Fixed"/>.
/// </summary>
/// <param name="Class">The audit class the rule covers.</param>
/// <param name="Mode">Indefinite or fixed.</param>
/// <param name="Days">Window length in days, or null for an indefinite rule.</param>
public sealed record AuditRetentionRule(AuditClass Class, RetentionMode Mode, int? Days);

/// <summary>
/// Retention policy for audit classes. The cutoff is a pure function of policy and time. Legal holds are the host's concern,
/// not this policy's.
/// </summary>
public interface IAuditRetentionPolicy
{
    /// <summary>Returns the rule in force for a class. Classes without an explicit rule are indefinite.</summary>
    /// <param name="auditClass">The class to look up.</param>
    AuditRetentionRule RuleFor(AuditClass auditClass);

    /// <summary>Rows of this class older than the returned instant may be pruned; null when the class is never pruned.</summary>
    /// <param name="auditClass">The class to compute the cutoff for.</param>
    /// <param name="now">The reference instant. The result is a pure function of this value and the policy.</param>
    DateTimeOffset? Horizon(AuditClass auditClass, DateTimeOffset now);
}

/// <summary>
/// Record of one purge run. Write it after the effect, never before, so a record never claims a purge that did not happen.
/// Runs are not themselves prunable.
/// </summary>
/// <param name="RunId">Unique id of the run.</param>
/// <param name="At">When the run finished.</param>
/// <param name="Actor">Canonical principal text (<c>kind:id</c>) of whoever started the run.</param>
/// <param name="Class">The audit class the run pruned.</param>
/// <param name="Horizon">The cutoff the run used.</param>
/// <param name="FirstSeq">First sequence number the run removed or sealed.</param>
/// <param name="LastSeq">Last sequence number the run removed or sealed.</param>
/// <param name="RowsAffected">Number of rows the run affected. Never negative.</param>
/// <param name="ShortenOverride">True when the run used a retention shortening that needed an explicit override.</param>
/// <param name="ReasonLabel">Slug stating why the override was used. Required when <paramref name="ShortenOverride"/> is true.</param>
public sealed record AuditRetentionRunRecord(
    Guid RunId,
    DateTimeOffset At,
    string Actor,
    AuditClass Class,
    DateTimeOffset Horizon,
    long FirstSeq,
    long LastSeq,
    long RowsAffected,
    bool ShortenOverride,
    string? ReasonLabel);
