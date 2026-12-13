namespace Cdax.Tabula.Tests;

// Tests for crypto-shred retention (issue #7).
public class CryptoShredTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _old = _now.AddDays(-400);

    private static readonly AuditRetentionPolicy _policy = new(
        [new AuditRetentionRule(AuditClass.DataRead, RetentionMode.Fixed, 365)],
        new Dictionary<AuditClass, int> { [AuditClass.DataRead] = 30 });

    private static AuditOperation Op(bool privileged = false, bool exempt = false, AuditClass cls = AuditClass.DataRead) =>
        new("ledger.note.read", "ledger", cls, ["id"], privileged, exempt, OperationStatus.Active, null, "doc shred test");

    private static ChainEntry Row(DateTimeOffset ts) =>
        ChainHasher.Append(new ChainId("tenant.a"), null, ts, "user:a", null, "ledger.note.read", "{}");

    private sealed class FakeShredder(bool result) : IKeyShredder
    {
        public List<string> Destroyed { get; } = [];

        public Task<bool> DestroyEpochAsync(string keyEpoch, CancellationToken ct = default)
        {
            Destroyed.Add(keyEpoch);
            return Task.FromResult(result);
        }
    }

    private static ShredRecord Record() =>
        new("epoch-7", new ChainId("tenant.a"), AuditClass.DataRead, 1, 3, _now.AddDays(-365), "retention_window");

    [Fact]
    public void Old_non_privileged_prunable_row_may_be_shredded()
    {
        Assert.True(CryptoShred.MayShredRow(Row(_old), Op(), _policy, _now));
    }

    [Fact]
    public void Privileged_rows_are_never_shredded()
    {
        Assert.False(CryptoShred.MayShredRow(Row(_old), Op(privileged: true), _policy, _now));
    }

    [Fact]
    public void Retention_exempt_and_never_pruned_classes_are_not_shredded()
    {
        Assert.False(CryptoShred.MayShredRow(Row(_old), Op(exempt: true), _policy, _now));
        Assert.False(CryptoShred.MayShredRow(Row(_old), Op(cls: AuditClass.Security), _policy, _now));
    }

    [Fact]
    public void Rows_inside_the_window_are_not_shredded()
    {
        Assert.False(CryptoShred.MayShredRow(Row(_now.AddDays(-10)), Op(), _policy, _now));
    }

    [Fact]
    public void One_kept_row_keeps_its_whole_epoch()
    {
        AuditOperation read = Op();
        AuditOperation breakGlass = Op(privileged: true, cls: AuditClass.DataRead);

        Assert.True(CryptoShred.EpochIsShreddable([(Row(_old), read), (Row(_old), read)], _policy, _now));
        Assert.False(CryptoShred.EpochIsShreddable([(Row(_old), read), (Row(_old), breakGlass)], _policy, _now));
        Assert.False(CryptoShred.EpochIsShreddable([], _policy, _now));
    }

    [Fact]
    public void Shred_record_round_trips_and_rejects_malformed_text()
    {
        ShredRecord record = Record();
        string payload = CryptoShred.Encode(record);

        Assert.True(CryptoShred.TryDecode(payload, out ShredRecord? decoded));
        Assert.Equal(record.KeyEpoch, decoded!.KeyEpoch);
        Assert.Equal(record.Chain, decoded.Chain);
        Assert.Equal(record.Class, decoded.Class);
        Assert.Equal(record.FirstSeq, decoded.FirstSeq);
        Assert.Equal(record.LastSeq, decoded.LastSeq);
        Assert.Equal(record.Horizon, decoded.Horizon);
        Assert.Equal(record.ReasonLabel, decoded.ReasonLabel);

        Assert.False(CryptoShred.TryDecode("key_epoch=x", out _));
        Assert.False(CryptoShred.TryDecode(payload.Replace("class=DataRead", "class=Nonsense"), out _));
        Assert.False(CryptoShred.TryDecode(payload.Replace("first=1", "first=9"), out _));
        Assert.Throws<ArgumentException>(() => CryptoShred.Encode(record with { KeyEpoch = "Bad Epoch" }));
    }

    [Fact]
    public async Task Shred_destroys_the_key_then_records_it_and_the_chain_still_verifies()
    {
        MemoryChainStore store = new();
        ChainId chain = new("tenant.a");
        await ChainWriter.AppendAsync(store, chain, _old, "user:a", null, "ledger.note.read", "{\"id\":\"n1\"}", TestContext.Current.CancellationToken);
        FakeShredder shredder = new(result: true);

        ShredResult result = await CryptoShred.ShredEpochAsync(shredder, store, Record(), _now, "system:retention", TestContext.Current.CancellationToken);

        Assert.True(result.KeyDestroyed);
        Assert.Equal(["epoch-7"], shredder.Destroyed);
        ChainAppended appended = Assert.IsType<ChainAppended>(result.Record);
        Assert.Equal(ShredRecord.OperationKind, appended.Entry.Kind);
        Assert.True(CryptoShred.TryDecode(appended.Entry.Payload, out _));
        Assert.True(ChainVerifier.Verify(chain, store.Entries(chain)).IsValid);
    }

    [Fact]
    public async Task No_record_is_written_when_the_key_is_not_confirmed_gone()
    {
        MemoryChainStore store = new();
        FakeShredder shredder = new(result: false);

        ShredResult result = await CryptoShred.ShredEpochAsync(shredder, store, Record(), _now, "system:retention", TestContext.Current.CancellationToken);

        Assert.False(result.KeyDestroyed);
        Assert.Null(result.Record);
        Assert.Empty(store.Entries(new ChainId("tenant.a")));
    }
}
