namespace Cdax.Tabula;

/// <summary>
/// Appends one entry to a chain through a storage provider. It reads the head, builds the next entry with
/// <see cref="ChainHasher"/>, and asks the store to append only if the head has not moved. A conflict is returned to the
/// caller unchanged; nothing retries silently.
/// </summary>
public static class ChainWriter
{
    /// <summary>Builds and appends the next entry on <paramref name="chain"/>.</summary>
    /// <param name="store">The storage provider.</param>
    /// <param name="chain">The chain to append to.</param>
    /// <param name="ts">When the entry is written.</param>
    /// <param name="actor">Canonical principal text of the actor.</param>
    /// <param name="onBehalfOf">Principal text of the party the actor acted for, or null.</param>
    /// <param name="kind">The operation kind.</param>
    /// <param name="payload">The payload text.</param>
    /// <param name="ct">Cancels the operation.</param>
    public static async Task<ChainAppendResult> AppendAsync(
        IAuditChainStore store,
        ChainId chain,
        DateTimeOffset ts,
        string actor,
        string? onBehalfOf,
        string kind,
        string payload,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(store);

        ChainEntry? head = await store.ReadHeadAsync(chain, ct).ConfigureAwait(false);
        ChainEntry entry = ChainHasher.Append(chain, head, ts, actor, onBehalfOf, kind, payload);
        return await store.TryAppendAsync(head, entry, ct).ConfigureAwait(false);
    }
}
