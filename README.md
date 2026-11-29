# Module.Tabula (Cdax.Tabula)

Tabula is a tamper-evident audit log library for .NET 10 (LTS) and .NET 11 (stable). It provides:

- **Named hash chains** (`ChainId`) with a canonical SHA-256 entry hash over length-prefixed fields.
- **A standalone verifier** (`ChainVerifier`) that needs only entries, with optional checkpoint and expected-head checks.
- **An operation vocabulary** (`IAuditOperationSource`, `AuditOperationRegistry`) so every audit kind is registered and a call with an unknown kind is detected.
- **Retention rules** (`AuditRetentionPolicy`, `AuditRetentionChanges`) per audit class, with floors, shortening overrides and purge-run checks.
- **Reason-tagged access-grant events** (`AccessGrantEvent`, `AuditPayloads.AccessGrantPayload`) with no free-text reasons in the log.
- **Anchor sink contract** (`IAnchorSink`) for publishing chain heads outside the machine.

The library holds contracts and pure logic only. It has no third-party package references, no database, no host, and no clock
other than the `DateTimeOffset` values you pass in. Storage, anchor providers and host wiring are your own modules.

## Packages

| Package | Contents |
|---|---|
| `Cdax.Tabula.Abstractions` | Contracts: `ChainId`, `ChainEntry`, `ChainVerification`, `AuditOperation`, `IAuditOperationSource`, `IAuditOperationRegistry`, `AuditClass`, `AuditRetentionRule`, `IAuditRetentionPolicy`, `AuditRetentionRunRecord`, `AccessGrantEvent`, `AccessGrantAction`, `IAnchorSink`, exceptions. |
| `Cdax.Tabula` | Logic: `ChainHasher`, `ChainVerifier`, `AuditOperationRegistry`, `AuditRetentionPolicy`, `AuditRetentionChanges`, `AuditPayloads`. |

Reference `Cdax.Tabula` to get both packages.

## Usage

### Append and verify a chain

```csharp
using Cdax.Tabula;

ChainId chain = ChainId.Default;                         // or new ChainId("notes.main")
ChainEntry first = ChainHasher.Append(chain, head: null, DateTimeOffset.UtcNow,
    actor: "user:42", onBehalfOf: null, kind: "notes.note.saved", payload: "{\"id\":\"n1\"}");
ChainEntry second = ChainHasher.Append(chain, first, DateTimeOffset.UtcNow,
    "user:42", null, "notes.note.deleted", "{\"id\":\"n1\"}");

ChainVerification result = ChainVerifier.Verify(chain, [first, second]);
// result.IsValid is true. Pass expectedHead to detect a chain cut short at the tail.
```

Store the entries in your own database. Each entry carries its own `PrevHash`, so an entry cannot be moved or altered without
breaking verification.

### Register the operation vocabulary

Each module declares the audit kinds it writes:

```csharp
using Cdax.Tabula;

public sealed class NotesAuditSource : IAuditOperationSource
{
    public string ModuleId => "notes";

    public IEnumerable<AuditOperation> Operations =>
    [
        new("notes.note.saved", "notes", AuditClass.DataWrite, ["id", "body_hash"],
            Privileged: false, RetentionExempt: false, OperationStatus.Active, null, "notes design, section 3"),
    ];
}

var registry = new AuditOperationRegistry([new NotesAuditSource()]);
AuditPayloads.Require(registry, "notes.note.saved", ["id", "body_hash"]);   // throws if a field is missing
```

`registry.RegistryHash` is a SHA-256 over the sorted vocabulary. Record it with your exports so a verifier can tell which
vocabulary was in force.

### Retention and purge runs

```csharp
using Cdax.Tabula;

var policy = new AuditRetentionPolicy(
    [new AuditRetentionRule(AuditClass.DataRead, RetentionMode.Fixed, 400)],
    floorDays: new Dictionary<AuditClass, int> { [AuditClass.DataRead] = 365 });

DateTimeOffset? cutoff = policy.Horizon(AuditClass.DataRead, DateTimeOffset.UtcNow);
// Security, Admin and System return null: they are never pruned.

// Shortening a window needs a reason label; lengthening does not.
AuditRetentionChanges.RequireOverride(
    current: policy.RuleFor(AuditClass.DataRead),
    proposed: new AuditRetentionRule(AuditClass.DataRead, RetentionMode.Fixed, 200),
    reasonLabel: "contract_end");   // throws if the label is missing
```

Write an `AuditRetentionRunRecord` after each purge and check it with `AuditRetentionChanges.Validate` first.

### Reason-tagged access grants

```csharp
using Cdax.Tabula;

var grant = new AccessGrantEvent(
    GrantId: Guid.NewGuid(),
    Grantor: "user:owner", Grantee: "user:auditor", Subject: "user:subject",
    ScopeKind: "logs", ScopeId: "app",
    ReasonTag: AccessGrantReason.Review, ReasonLabel: "quarterly_review",
    ExpiresAt: DateTimeOffset.UtcNow.AddHours(1), ApprovalId: null);

string payload = AuditPayloads.AccessGrantPayload(grant, AccessGrantAction.Issued, DateTimeOffset.UtcNow);
// "action=issued;grant_id=...;reason_label=quarterly_review;reason_tag=review;scope_kind=logs"
```

The payload carries the reason tag and label only. It throws before anything is written when the grant has no reason or has
already expired.

### Anchoring a chain head

Implement `IAnchorSink` in your own module (for example, a git repository or a file) and publish an `AnchorCheckpoint`
whenever you want an external record of the head. Keep the anchored hash and pass it to `ChainVerifier.Verify` as
`expectedHead` later.

### Partitioning by tenant

Each `ChainId` is an independent chain, and the chain name is part of every hash, so an entry cannot move between chains.
A host that serves many tenants gives each one its own chain (for example `tenant.<id>`, within the `ChainId` name rules) and
verifies each chain separately. `ChainVerifier.VerifyAll` splits a mixed export by chain for you.

### Unknown kinds and registry snapshots

`AuditPayloads.CheckKind` takes an `UnknownKindMode`. `Reject` (the default for production writes) throws
`UnknownAuditOperationException`; `Flag` accepts the entry and reports it as flagged, for staged rollouts.
`AuditOperationRegistry.Snapshot(at)` returns an `AuditVocabularySnapshot` (registry hash, operation count, time) to write
with your chain or export.

### Access-grant reasons

`AccessGrantReason.Unspecified` is the default value and is always refused. A grant must name a real reason tag.

## Build and test

Targets `net10.0` (current LTS) and `net11.0` (current stable). Build with the .NET 11 SDK pinned in `global.json` (11.0.100 or a later feature band); the .NET 10 runtime runs the net10.0 tests. A .NET 12 preview job is advisory.

```sh
./build.sh      # restore, build in Release with warnings as errors, test, and dotnet format --verify-no-changes
```

No network, database or hardware is needed for the tests.

## Design references

Code comments cite section numbers such as "doc 81" or "doc 85". They refer to the design documents of the Bazaar platform
(`codex-alchemist-dev/Bazaar`, `docs/design/`), which drove this library. They are provenance, not a dependency.

## Licence

AGPL-3.0-only. See `LICENSE`.
