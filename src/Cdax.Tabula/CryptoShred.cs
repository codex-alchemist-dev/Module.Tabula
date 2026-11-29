using System.Globalization;
using System.Text.RegularExpressions;

namespace Cdax.Tabula;

/// <summary>Outcome of a shred attempt.</summary>
/// <param name="KeyDestroyed">True when the host confirmed the key is gone.</param>
/// <param name="Record">The result of appending the shred entry, or null when the key was not destroyed.</param>
public sealed record ShredResult(bool KeyDestroyed, ChainAppendResult? Record);

/// <summary>
/// Crypto-shred rules and orchestration. Rows are never deleted. An epoch's key is destroyed, and only then is the shred
/// recorded on the chain, so a record never claims a shred that did not happen.
/// </summary>
public static partial class CryptoShred
{
    /// <summary>Whether one row may be shredded: its operation may be pruned, it is not privileged, and it is past the horizon.</summary>
    /// <param name="entry">The row.</param>
    /// <param name="operation">The registered operation the row records.</param>
    /// <param name="policy">The retention policy in force.</param>
    /// <param name="now">The reference instant.</param>
    public static bool MayShredRow(ChainEntry entry, AuditOperation operation, IAuditRetentionPolicy policy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(policy);

        if (operation.Privileged || !AuditRetentionPolicy.MayPrune(operation))
        {
            return false;
        }

        DateTimeOffset? horizon = policy.Horizon(operation.Class, now);
        return horizon is not null && entry.Ts < horizon.Value;
    }

    /// <summary>
    /// Whether an epoch may be shredded. An epoch key is shared by all its rows, so one row that must be kept (a privileged
    /// row such as break-glass, or a row inside its window) keeps the whole epoch. An empty epoch is not shreddable.
    /// </summary>
    /// <param name="rows">Every row encrypted under the epoch, with its operation.</param>
    /// <param name="policy">The retention policy in force.</param>
    /// <param name="now">The reference instant.</param>
    public static bool EpochIsShreddable(IEnumerable<(ChainEntry Entry, AuditOperation Operation)> rows, IAuditRetentionPolicy policy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rows);

        bool any = false;
        foreach ((ChainEntry entry, AuditOperation operation) in rows)
        {
            any = true;
            if (!MayShredRow(entry, operation, policy, now))
            {
                return false;
            }
        }

        return any;
    }

    /// <summary>Encodes a shred record as a payload: sorted <c>key=value</c> pairs separated by <c>;</c>.</summary>
    /// <param name="record">The record.</param>
    /// <exception cref="ArgumentException">The epoch id or reason label is malformed.</exception>
    public static string Encode(ShredRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!EpochPattern().IsMatch(record.KeyEpoch))
        {
            throw new ArgumentException("Key epoch must match ^[a-z0-9][a-z0-9._-]{0,63}$.", nameof(record));
        }

        if (!LabelPattern().IsMatch(record.ReasonLabel))
        {
            throw new ArgumentException("Reason label must match ^[a-z][a-z0-9_]{0,31}$.", nameof(record));
        }

        return string.Join(';',
            $"chain={record.Chain.Value}",
            $"class={record.Class}",
            $"first={record.FirstSeq.ToString(CultureInfo.InvariantCulture)}",
            $"horizon_ticks={record.Horizon.ToUniversalTime().UtcTicks.ToString(CultureInfo.InvariantCulture)}",
            $"key_epoch={record.KeyEpoch}",
            $"last={record.LastSeq.ToString(CultureInfo.InvariantCulture)}",
            $"reason_label={record.ReasonLabel}");
    }

    /// <summary>Decodes a shred payload. Returns false for anything that is not exactly a shred payload.</summary>
    /// <param name="payload">The payload text.</param>
    /// <param name="record">The decoded record, or null.</param>
    public static bool TryDecode(string payload, out ShredRecord? record)
    {
        record = null;
        if (payload is null)
        {
            return false;
        }

        Dictionary<string, string> fields = new(StringComparer.Ordinal);
        foreach (string part in payload.Split(';'))
        {
            int eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0 || !fields.TryAdd(part[..eq], part[(eq + 1)..]))
            {
                return false;
            }
        }

        string[] required = ["chain", "class", "first", "horizon_ticks", "key_epoch", "last", "reason_label"];
        if (fields.Count != required.Length || required.Any(k => !fields.ContainsKey(k)))
        {
            return false;
        }

        if (!EpochPattern().IsMatch(fields["key_epoch"]) || !LabelPattern().IsMatch(fields["reason_label"]) ||
            !Enum.TryParse(fields["class"], ignoreCase: false, out AuditClass auditClass) || !Enum.IsDefined(auditClass) ||
            !long.TryParse(fields["first"], NumberStyles.None, CultureInfo.InvariantCulture, out long first) ||
            !long.TryParse(fields["last"], NumberStyles.None, CultureInfo.InvariantCulture, out long last) ||
            !long.TryParse(fields["horizon_ticks"], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) ||
            first < 1 || last < first)
        {
            return false;
        }

        try
        {
            record = new ShredRecord(
                fields["key_epoch"],
                new ChainId(fields["chain"]),
                auditClass,
                first,
                last,
                new DateTimeOffset(ticks, TimeSpan.Zero),
                fields["reason_label"]);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Destroys the epoch key through the host, then records the shred on the chain. If the key is not confirmed gone, nothing
    /// is recorded and the result says so.
    /// </summary>
    /// <param name="shredder">The host's key destroyer.</param>
    /// <param name="store">The chain store the shred entry is written to.</param>
    /// <param name="record">The shred to perform and record.</param>
    /// <param name="ts">When the shred entry is written.</param>
    /// <param name="actor">Canonical principal text of whoever started the shred.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static async Task<ShredResult> ShredEpochAsync(
        IKeyShredder shredder,
        IAuditChainStore store,
        ShredRecord record,
        DateTimeOffset ts,
        string actor,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shredder);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(record);

        bool destroyed = await shredder.DestroyEpochAsync(record.KeyEpoch, ct).ConfigureAwait(false);
        if (!destroyed)
        {
            return new ShredResult(false, null);
        }

        ChainAppendResult written = await ChainWriter.AppendAsync(
            store, record.Chain, ts, actor, null, ShredRecord.OperationKind, Encode(record), ct).ConfigureAwait(false);
        return new ShredResult(true, written);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex EpochPattern();

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();
}
