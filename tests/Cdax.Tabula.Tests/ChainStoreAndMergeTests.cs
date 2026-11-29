namespace Cdax.Tabula.Tests;

// Tests for the chain storage contract (issue #5) and device-to-server merges (issue #4).
public class ChainStoreAndMergeTests
{
    private static readonly DateTimeOffset _t0 = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    /// <summary>In-memory provider used only by tests. It mirrors the contract: head check and insert in one step.</summary>
    private sealed class MemoryStore : IAuditChainStore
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

    /// <summary>Store that reports a stale head on the first read, to force a conflict.</summary>
    private sealed class StaleFirstReadStore(MemoryStore inner) : IAuditChainStore
    {
        private bool _stale = true;

        public Task<ChainEntry?> ReadHeadAsync(ChainId chain, CancellationToken ct = default)
        {
            if (_stale)
            {
                _stale = false;
                return Task.FromResult<ChainEntry?>(null);
            }

            return inner.ReadHeadAsync(chain, ct);
        }

        public Task<ChainAppendResult> TryAppendAsync(ChainEntry? expectedHead, ChainEntry entry, CancellationToken ct = default) =>
            inner.TryAppendAsync(expectedHead, entry, ct);
    }

    [Fact]
    public async Task Writer_appends_in_sequence_through_the_store()
    {
        MemoryStore store = new();
        ChainId chain = new("tenant.a");

        ChainAppendResult first = await ChainWriter.AppendAsync(store, chain, _t0, "user:a", null, "ledger.note.saved", "{}", TestContext.Current.CancellationToken);
        ChainAppendResult second = await ChainWriter.AppendAsync(store, chain, _t0.AddMinutes(1), "user:a", null, "ledger.note.saved", "{}", TestContext.Current.CancellationToken);

        Assert.IsType<ChainAppended>(first);
        Assert.IsType<ChainAppended>(second);
        Assert.True(ChainVerifier.Verify(chain, store.Entries(chain)).IsValid);
        Assert.Equal(2, store.Entries(chain)[1].Seq);
    }

    [Fact]
    public async Task A_head_that_moved_under_the_writer_is_reported_as_a_conflict_and_nothing_is_stored()
    {
        MemoryStore store = new();
        ChainId chain = new("tenant.a");
        await ChainWriter.AppendAsync(store, chain, _t0, "user:a", null, "ledger.note.saved", "{}", TestContext.Current.CancellationToken);

        ChainAppendResult result = await ChainWriter.AppendAsync(
            new StaleFirstReadStore(store), chain, _t0.AddMinutes(1), "user:a", null, "ledger.note.saved", "{}", TestContext.Current.CancellationToken);

        ChainConflict conflict = Assert.IsType<ChainConflict>(result);
        Assert.Equal(1, conflict.ActualHead!.Seq);
        Assert.Single(store.Entries(chain));
    }

    private static (ChainMergeRecord Record, List<ChainEntry> Device, List<ChainEntry> Server) BuildMerge()
    {
        ChainId device = new("device.phone");
        ChainId server = new("tenant.a");

        List<ChainEntry> deviceEntries = [];
        ChainEntry? dHead = null;
        for (int i = 0; i < 3; i++)
        {
            dHead = ChainHasher.Append(device, dHead, _t0.AddMinutes(i), "device:phone", null, "ledger.note.saved", $"{{\"n\":{i}}}");
            deviceEntries.Add(dHead);
        }

        List<ChainEntry> serverEntries = [];
        ChainEntry? sHead = null;
        sHead = ChainHasher.Append(server, sHead, _t0, "user:a", null, "ledger.note.saved", "{}");
        serverEntries.Add(sHead);

        ChainMergeRecord record = new(device, dHead!.Seq, dHead.Hash);
        sHead = ChainHasher.Append(server, sHead, _t0.AddMinutes(5), "system:sync", null, ChainMergeRecord.OperationKind,
            ChainMergeVerifier.Encode(record));
        serverEntries.Add(sHead);

        return (record, deviceEntries, serverEntries);
    }

    [Fact]
    public void A_merge_verifies_when_the_device_history_and_merge_entry_match()
    {
        (ChainMergeRecord record, List<ChainEntry> device, List<ChainEntry> server) = BuildMerge();

        ChainMergeVerification result = ChainMergeVerifier.Verify(record, device, server, server[^1].Seq);

        Assert.True(result.IsValid, result.Reason);
    }

    [Fact]
    public void A_device_entry_added_after_the_recorded_head_is_refused()
    {
        (ChainMergeRecord record, List<ChainEntry> device, List<ChainEntry> server) = BuildMerge();
        device.Add(ChainHasher.Append(record.DeviceChain, device[^1], _t0.AddMinutes(9), "device:phone", null, "ledger.note.saved", "{}"));

        Assert.False(ChainMergeVerifier.Verify(record, device, server, server[^1].Seq).IsValid);
    }

    [Fact]
    public void A_tampered_device_entry_is_refused()
    {
        (ChainMergeRecord record, List<ChainEntry> device, List<ChainEntry> server) = BuildMerge();
        device[1] = device[1] with { Payload = "{\"n\":99}" };

        ChainMergeVerification result = ChainMergeVerifier.Verify(record, device, server, server[^1].Seq);

        Assert.False(result.IsValid);
        Assert.Contains("device chain", result.Reason);
    }

    [Fact]
    public void A_merge_entry_that_records_another_head_is_refused()
    {
        (ChainMergeRecord record, List<ChainEntry> device, List<ChainEntry> server) = BuildMerge();
        ChainMergeRecord other = record with { DeviceHeadSeq = 2 };
        List<ChainEntry> wrongServer = [.. server[..^1], ChainHasher.Append(server[0].Chain, server[^2], _t0.AddMinutes(5), "system:sync", null,
            ChainMergeRecord.OperationKind, ChainMergeVerifier.Encode(other))];

        ChainMergeVerification result = ChainMergeVerifier.Verify(record, device, wrongServer, wrongServer[^1].Seq);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Merge_payload_round_trips_and_rejects_malformed_text()
    {
        (ChainMergeRecord record, _, _) = BuildMerge();
        string payload = ChainMergeVerifier.Encode(record);

        Assert.True(ChainMergeVerifier.TryDecode(payload, out ChainMergeRecord? decoded));
        Assert.Equal(record.DeviceChain, decoded!.DeviceChain);
        Assert.Equal(record.DeviceHeadSeq, decoded.DeviceHeadSeq);
        Assert.Equal(record.DeviceHeadHash, decoded.DeviceHeadHash);

        Assert.False(ChainMergeVerifier.TryDecode("device_chain=x;device_head_seq=1", out _));
        Assert.False(ChainMergeVerifier.TryDecode(payload.Replace("device_head_seq=3", "device_head_seq=-3"), out _));
        Assert.False(ChainMergeVerifier.TryDecode(payload.Replace(";", ";extra=1;"), out _));
    }
}
