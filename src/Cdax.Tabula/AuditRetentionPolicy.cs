namespace Cdax.Tabula;

/// <summary>
/// Retention per audit class. The default is keep forever. Security, Admin and System are never pruned and cannot be set to a
/// window. Floors for prunable classes are supplied by the host, so this library hard-codes no number; a window shorter than
/// its floor is refused.
/// </summary>
/// <example>
/// <code>
/// var policy = new AuditRetentionPolicy(
///     [new AuditRetentionRule(AuditClass.DataRead, RetentionMode.Fixed, 400)],
///     new Dictionary&lt;AuditClass, int&gt; { [AuditClass.DataRead] = 365 });
/// DateTimeOffset? cutoff = policy.Horizon(AuditClass.DataRead, DateTimeOffset.UtcNow);
/// </code>
/// </example>
public sealed class AuditRetentionPolicy : IAuditRetentionPolicy
{
    private readonly Dictionary<AuditClass, AuditRetentionRule> _rules = [];

    /// <summary>Keep-forever policy for every class.</summary>
    public static AuditRetentionPolicy KeepForever { get; } = new([], null);

    /// <summary>Creates a policy from rules. Classes without a rule stay indefinite.</summary>
    /// <param name="rules">Rules to apply; classes not listed stay indefinite.</param>
    /// <param name="floorDays">Minimum window per class; classes not listed have no floor beyond 1 day.</param>
    /// <exception cref="ArgumentException">A rule is malformed, targets a never-pruned class, or is below its floor.</exception>
    public AuditRetentionPolicy(IEnumerable<AuditRetentionRule> rules, IReadOnlyDictionary<AuditClass, int>? floorDays = null)
    {
        ArgumentNullException.ThrowIfNull(rules);

        foreach (AuditRetentionRule rule in rules)
        {
            if (!_rules.TryAdd(rule.Class, rule))
            {
                throw new ArgumentException($"Duplicate rule for {rule.Class}.", nameof(rules));
            }

            Validate(rule, floorDays);
        }
    }

    /// <summary>Whether rows of the class may ever be pruned. Security, Admin and System never are.</summary>
    /// <param name="auditClass">The class to check.</param>
    public static bool IsPrunable(AuditClass auditClass) => auditClass is AuditClass.DataRead or AuditClass.DataWrite;

    /// <summary>
    /// Whether an operation's rows may be pruned at all. Retention-exempt operations are never pruned, whatever their class.
    /// </summary>
    /// <param name="operation">The registered operation.</param>
    public static bool MayPrune(AuditOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return !operation.RetentionExempt && IsPrunable(operation.Class);
    }

    /// <inheritdoc />
    public AuditRetentionRule RuleFor(AuditClass auditClass) =>
        _rules.TryGetValue(auditClass, out AuditRetentionRule? rule)
            ? rule
            : new AuditRetentionRule(auditClass, RetentionMode.Indefinite, null);

    /// <inheritdoc />
    public DateTimeOffset? Horizon(AuditClass auditClass, DateTimeOffset now)
    {
        AuditRetentionRule rule = RuleFor(auditClass);
        return rule.Mode == RetentionMode.Fixed ? now.AddDays(-rule.Days!.Value) : null;
    }

    private static void Validate(AuditRetentionRule rule, IReadOnlyDictionary<AuditClass, int>? floorDays)
    {
        if (rule.Mode == RetentionMode.Indefinite)
        {
            if (rule.Days is not null)
            {
                throw new ArgumentException($"{rule.Class}: an indefinite rule carries no days.");
            }

            return;
        }

        if (!IsPrunable(rule.Class))
        {
            throw new ArgumentException($"{rule.Class} is never pruned and cannot have a fixed window.");
        }

        int floor = 1;
        if (floorDays is not null && floorDays.TryGetValue(rule.Class, out int configured))
        {
            floor = Math.Max(floor, configured);
        }

        if (rule.Days is not int days || days < floor)
        {
            throw new ArgumentException($"{rule.Class}: window must be at least {floor} days.");
        }
    }
}
