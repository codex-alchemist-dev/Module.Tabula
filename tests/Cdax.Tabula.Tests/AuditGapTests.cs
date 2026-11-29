namespace Cdax.Tabula.Tests;

// Tests for the gaps G1, G4, G6 and G7 listed for the Resibo ledger (Module.Tabula issues #3, #6, #8 and #9).
public class AuditGapTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);

    private sealed class Source(string module, params AuditOperation[] ops) : IAuditOperationSource
    {
        public string ModuleId => module;

        public IEnumerable<AuditOperation> Operations => ops;
    }

    private static AuditOperation Op(string kind) =>
        new(kind, "ledger", AuditClass.Admin, ["who"], Privileged: true, RetentionExempt: true, OperationStatus.Active, null, "doc gap test");

    private static AccessGrantEvent Grant(AccessGrantReason reason) =>
        new(Guid.NewGuid(), "user:owner", "user:auditor", null, "logs", "app", reason, "ticket_review", _now.AddHours(1), null);

    // G7: a grant with no reason must be refused, not silently read as the first enum member.
    [Fact]
    public void Default_reason_tag_is_refused()
    {
        AccessGrantEvent unset = Grant(default);

        Assert.Throws<ArgumentException>(() => unset.Validate(_now));
        Assert.Throws<ArgumentException>(() => AuditPayloads.AccessGrantPayload(unset, AccessGrantAction.Issued, _now));
        Assert.Throws<ArgumentException>(() => Grant(AccessGrantReason.Unspecified).Validate(_now));
    }

    [Theory]
    [InlineData(AccessGrantReason.Support)]
    [InlineData(AccessGrantReason.Incident)]
    [InlineData(AccessGrantReason.Legal)]
    [InlineData(AccessGrantReason.Recovery)]
    [InlineData(AccessGrantReason.Maintenance)]
    [InlineData(AccessGrantReason.Review)]
    [InlineData(AccessGrantReason.Investigation)]
    [InlineData(AccessGrantReason.Other)]
    public void Every_real_reason_tag_still_validates_and_writes_its_name(AccessGrantReason reason)
    {
        Grant(reason).Validate(_now);

        string payload = AuditPayloads.AccessGrantPayload(Grant(reason), AccessGrantAction.Issued, _now);

        Assert.Contains($"reason_tag={reason.ToString().ToLowerInvariant()}", payload);
    }

    // G6: reject keeps the throw; flag accepts and reports the kind as flagged.
    [Fact]
    public void Reject_mode_throws_for_an_unknown_kind()
    {
        AuditOperationRegistry registry = new([new Source("ledger", Op("ledger.note.saved"))]);

        UnknownAuditOperationException ex = Assert.Throws<UnknownAuditOperationException>(() =>
            AuditPayloads.CheckKind(registry, "ledger.note.lost", UnknownKindMode.Reject));
        Assert.Equal("ledger.note.lost", ex.Kind);
    }

    [Fact]
    public void Flag_mode_accepts_an_unknown_kind_and_reports_it()
    {
        AuditOperationRegistry registry = new([new Source("ledger", Op("ledger.note.saved"))]);

        AuditKindCheck unknown = AuditPayloads.CheckKind(registry, "ledger.note.lost", UnknownKindMode.Flag);
        AuditKindCheck known = AuditPayloads.CheckKind(registry, "ledger.note.saved", UnknownKindMode.Flag);

        Assert.False(unknown.IsKnown);
        Assert.True(unknown.Flagged);
        Assert.True(known.IsKnown);
        Assert.False(known.Flagged);
    }

    [Fact]
    public void Snapshot_records_the_registry_hash_and_count_and_changes_with_the_vocabulary()
    {
        AuditOperationRegistry one = new([new Source("ledger", Op("ledger.note.saved"))]);
        AuditOperationRegistry two = new([new Source("ledger", Op("ledger.note.saved"), Op("ledger.note.deleted"))]);

        AuditVocabularySnapshot snap = one.Snapshot(_now);

        Assert.Equal(one.RegistryHash, snap.RegistryHash);
        Assert.Equal(1, snap.OperationCount);
        Assert.Equal(_now, snap.At);
        Assert.NotEqual(snap.RegistryHash, two.Snapshot(_now).RegistryHash);
    }

    // G4: the hash covers the stored payload as given, so an opaque (encrypted) payload verifies with no key present.
    [Fact]
    public void Opaque_encrypted_payload_verifies_as_stored_and_fails_on_one_changed_byte()
    {
        const string cipher = "v1:aes-gcm:keyepoch-7:AAECAwQFBgcICQoL:ZGVhZGJlZWY=";
        List<ChainEntry> chain = [];
        ChainEntry? head = null;
        for (int i = 0; i < 3; i++)
        {
            head = ChainHasher.Append(ChainId.Default, head, _now.AddMinutes(i), "user:a", null, "ledger.field.changed", cipher + i);
            chain.Add(head);
        }

        Assert.True(ChainVerifier.Verify(ChainId.Default, chain).IsValid);

        List<ChainEntry> tampered = [.. chain];
        tampered[1] = tampered[1] with { Payload = tampered[1].Payload.Replace("ZGVh", "ZGVi") };
        ChainVerification result = ChainVerifier.Verify(ChainId.Default, tampered);

        Assert.False(result.IsValid);
        Assert.Equal(1, result.FailedIndex);
        Assert.Equal(ChainFailure.HashMismatch, result.Failure);
    }

    // G1: one chain per tenant. Entries of one tenant never verify as another tenant's chain.
    [Fact]
    public void Tenant_chains_stay_separate_and_do_not_verify_as_each_other()
    {
        ChainId tenantA = new("tenant.a");
        ChainId tenantB = new("tenant.b");
        ChainEntry a1 = ChainHasher.Append(tenantA, null, _now, "user:a", null, "ledger.note.saved", "{}");
        ChainEntry b1 = ChainHasher.Append(tenantB, null, _now, "user:b", null, "ledger.note.saved", "{}");

        Assert.Equal(ChainFailure.WrongChain, ChainVerifier.Verify(tenantB, [a1]).Failure);

        IReadOnlyDictionary<ChainId, ChainVerification> results = ChainVerifier.VerifyAll([a1, b1]);
        Assert.True(results[tenantA].IsValid);
        Assert.True(results[tenantB].IsValid);
    }
}
