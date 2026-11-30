using Cdax.Core;

namespace Cdax.Tabula.Tests;

public class PublicApiTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);

    private static AuditOperation Op(string kind, AuditClass cls = AuditClass.DataWrite, bool exempt = false, params string[] fields) =>
        new(kind, "notes", cls, fields, Privileged: false, RetentionExempt: exempt, OperationStatus.Active, null, "doc test");

    private sealed class Source(params AuditOperation[] ops) : IAuditOperationSource
    {
        public string ModuleId => "notes";

        public IEnumerable<AuditOperation> Operations => ops;
    }

    private static AccessGrantEvent Grant(string reasonLabel = "quarterly_review", DateTimeOffset? expires = null) =>
        new(Guid.Parse("11111111-2222-3333-4444-555555555555"), Principal.User("owner"), Principal.User("auditor"), Principal.User("subject"),
            "logs", "app", AccessGrantReason.Review, reasonLabel, expires ?? _now.AddHours(1), null);

    [Fact]
    public void Kind_of_access_grant_action_matches_registered_kinds()
    {
        foreach (AccessGrantAction action in Enum.GetValues<AccessGrantAction>())
        {
            Assert.Contains(AccessGrantEvent.KindOf(action), AccessGrantEvent.OperationKinds);
        }
    }

    [Fact]
    public void Access_grant_payload_is_canonical_and_carries_no_free_text()
    {
        string first = AuditPayloads.AccessGrantPayload(Grant(), AccessGrantAction.Issued, _now);
        string second = AuditPayloads.AccessGrantPayload(Grant(), AccessGrantAction.Issued, _now);

        Assert.Equal(first, second);
        Assert.Equal(
            "action=issued;grant_id=11111111-2222-3333-4444-555555555555;reason_label=quarterly_review;reason_tag=review;scope_kind=logs",
            first);
        Assert.DoesNotContain("user:subject", first);
    }

    [Fact]
    public void Access_grant_payload_refuses_a_grant_that_has_expired()
    {
        Assert.Throws<ArgumentException>(() =>
            AuditPayloads.AccessGrantPayload(Grant(expires: _now.AddMinutes(-1)), AccessGrantAction.Used, _now));
    }

    [Fact]
    public void Require_rejects_unknown_kind_and_missing_fields()
    {
        AuditOperationRegistry registry = new([new Source(Op("notes.note.saved", AuditClass.DataWrite, false, "id", "body"))]);

        Assert.Throws<UnknownAuditOperationException>(() => AuditPayloads.Require(registry, "notes.note.gone", ["id"]));
        MissingAuditPayloadFieldException missing = Assert.Throws<MissingAuditPayloadFieldException>(() =>
            AuditPayloads.Require(registry, "notes.note.saved", ["id"]));
        Assert.Equal("body", missing.Field);

        AuditPayloads.Require(registry, "notes.note.saved", ["id", "body", "extra"]);
    }

    [Fact]
    public void Retention_exempt_or_non_prunable_operations_may_not_be_pruned()
    {
        Assert.False(AuditRetentionPolicy.MayPrune(Op("notes.note.saved", AuditClass.DataWrite, exempt: true)));
        Assert.False(AuditRetentionPolicy.MayPrune(Op("notes.admin.changed", AuditClass.Admin)));
        Assert.True(AuditRetentionPolicy.MayPrune(Op("notes.note.read", AuditClass.DataRead)));
    }

    [Fact]
    public void Shortening_needs_a_reason_label_and_lengthening_does_not()
    {
        AuditRetentionRule indefinite = new(AuditClass.DataRead, RetentionMode.Indefinite, null);
        AuditRetentionRule fixed400 = new(AuditClass.DataRead, RetentionMode.Fixed, 400);
        AuditRetentionRule fixed800 = new(AuditClass.DataRead, RetentionMode.Fixed, 800);

        Assert.True(AuditRetentionChanges.IsShortening(indefinite, fixed400));
        Assert.True(AuditRetentionChanges.IsShortening(fixed800, fixed400));
        Assert.False(AuditRetentionChanges.IsShortening(fixed400, fixed800));
        Assert.False(AuditRetentionChanges.IsShortening(fixed400, indefinite));

        Assert.Throws<ArgumentException>(() => AuditRetentionChanges.RequireOverride(indefinite, fixed400, null));
        Assert.Throws<ArgumentException>(() => AuditRetentionChanges.RequireOverride(indefinite, fixed400, "Bad Label"));
        AuditRetentionChanges.RequireOverride(indefinite, fixed400, "legal_retention_cut");
        AuditRetentionChanges.RequireOverride(fixed400, indefinite, null);
    }

    [Fact]
    public void Run_records_are_checked_before_they_are_written()
    {
        AuditRetentionRunRecord ok = new(Guid.NewGuid(), _now, Principal.System("retention"), AuditClass.DataRead, _now.AddDays(-400), 1, 10, 10, false, null);
        AuditRetentionChanges.Validate(ok);

        AuditRetentionRunRecord reversed = ok with { FirstSeq = 11 };
        Assert.Throws<ArgumentException>(() => AuditRetentionChanges.Validate(reversed));

        AuditRetentionRunRecord negative = ok with { RowsAffected = -1 };
        Assert.Throws<ArgumentException>(() => AuditRetentionChanges.Validate(negative));

        AuditRetentionRunRecord overrideNoLabel = ok with { ShortenOverride = true };
        Assert.Throws<ArgumentException>(() => AuditRetentionChanges.Validate(overrideNoLabel));

        AuditRetentionRunRecord security = ok with { Class = AuditClass.Security };
        Assert.Throws<ArgumentException>(() => AuditRetentionChanges.Validate(security));
    }

    [Fact]
    public void Chain_verifier_reports_the_first_broken_entry_with_its_failure()
    {
        ChainId chain = ChainId.Default;
        ChainEntry a = ChainHasher.Append(chain, null, _now, new PrincipalAction(Principal.User("1")), "notes.note.saved", "{}");
        ChainEntry b = ChainHasher.Append(chain, a, _now.AddSeconds(1), new PrincipalAction(Principal.User("1")), "notes.note.saved", "{}");
        ChainEntry tampered = b with { Payload = "{\"x\":1}" };

        ChainVerification result = ChainVerifier.Verify(chain, [a, tampered]);

        Assert.False(result.IsValid);
        Assert.Equal(1, result.FailedIndex);
        Assert.Equal(2, result.FailedSeq);
        Assert.Equal(ChainFailure.HashMismatch, result.Failure);
    }
}
