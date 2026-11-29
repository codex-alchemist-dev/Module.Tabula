namespace Cdax.Tabula.Tests;

/// <summary>In-memory provider for tests. It mirrors the contract: head check and insert in one step.</summary>
internal sealed class MemoryChainStore : IAuditChainStore
{
    private readonly Dictionary<ChainId, List<ChainEntry>> _chains = [];

    public Task<ChainEntry?> ReadHeadAsync(ChainId chain, CancellationToken ct = default) =>
        Task.FromResult(_chains.TryGetValue(chain, out List<ChainEntry>? list) && list.Count > 0 ? list[^1] : null);

    public Task<ChainAppendResult> TryAppendAsync(ChainEntry? expectedHead, ChainEntry entry, CancellationToken ct = default)
    {
        ChainEntry? actual = ReadHeadAsync(entry.Chain, ct).GetAwaiter().GetResult();
        if (!SameHead(expectedHead, actual))
        {
            return Task.FromResult<ChainAppendResult>(new ChainConflict(actual));
        }

        if (!_chains.TryGetValue(entry.Chain, out List<ChainEntry>? list))
        {
            _chains[entry.Chain] = list = [];
        }

        list.Add(entry);
        return Task.FromResult<ChainAppendResult>(new ChainAppended(entry));
    }

    public List<ChainEntry> Entries(ChainId chain) =>
        _chains.TryGetValue(chain, out List<ChainEntry>? list) ? list : [];

    private static bool SameHead(ChainEntry? a, ChainEntry? b) =>
        a is null || b is null ? a is null && b is null : a.Seq == b.Seq && a.Hash.AsSpan().SequenceEqual(b.Hash);
}
