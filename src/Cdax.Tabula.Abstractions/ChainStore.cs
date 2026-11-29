namespace Cdax.Tabula;

/// <summary>
/// Outcome of appending one entry through <see cref="IAuditChainStore"/>. Conflicts are data, not exceptions: the caller
/// decides whether to re-read the head and retry.
/// </summary>
public abstract record ChainAppendResult;

/// <summary>The entry was appended and is now the chain head.</summary>
/// <param name="Entry">The entry that was stored.</param>
public sealed record ChainAppended(ChainEntry Entry) : ChainAppendResult;

/// <summary>The chain head was not the expected one, so nothing was appended.</summary>
/// <param name="ActualHead">The head the store found, or null when the chain is empty.</param>
public sealed record ChainConflict(ChainEntry? ActualHead) : ChainAppendResult;

/// <summary>
/// Storage contract for named chains. Providers (database, file, device store) live in host or database modules, never in
/// this library. A provider must perform the head check and the insert atomically, and must join the caller's ambient
/// transaction when one is open, so an audit entry commits together with the data change it records.
/// </summary>
public interface IAuditChainStore
{
    /// <summary>Returns the current head of a chain, or null when the chain is empty.</summary>
    /// <param name="chain">The chain to read.</param>
    /// <param name="ct">Cancels the read.</param>
    Task<ChainEntry?> ReadHeadAsync(ChainId chain, CancellationToken ct = default);

    /// <summary>
    /// Appends <paramref name="entry"/> only when the stored head still equals <paramref name="expectedHead"/> (same sequence
    /// number and hash, or both absent for an empty chain). Otherwise returns <see cref="ChainConflict"/> and stores nothing.
    /// </summary>
    /// <param name="expectedHead">The head the entry was built on, or null for an empty chain.</param>
    /// <param name="entry">The entry to append. Its sequence must be the expected head's sequence plus one.</param>
    /// <param name="ct">Cancels the append.</param>
    Task<ChainAppendResult> TryAppendAsync(ChainEntry? expectedHead, ChainEntry entry, CancellationToken ct = default);
}
