# Cdax.Tabula

Tabula is the tamper-evident audit log library: named hash chains, a canonical entry hash,
a standalone chain verifier, a registered operation vocabulary, a per-class retention policy,
a reason-tagged access-grant event, and the anchor-sink contract for publishing chain heads.

It is a shared library in the CDAX family. It holds contracts and pure logic only, with
no third-party packages, no database, no host and no clock beyond the `DateTimeOffset` values
passed in. Storage, anchoring providers and any host-specific vocabulary belong to the
consuming program as its own modules.

## Packages

| Project | Contents |
|---|---|
| `Cdax.Tabula.Abstractions` | Contracts: `ChainId`, `ChainEntry`, `ChainVerification`, `AuditOperation`, `IAuditOperationSource`, `IAuditOperationRegistry`, `AuditClass`, `AuditRetentionRule`, `IAuditRetentionPolicy`, `AccessGrantEvent`, `IAnchorSink`. |
| `Cdax.Tabula` | Logic: `ChainHasher` (canonical SHA-256 over length-prefixed fields), `ChainVerifier` (standalone verification, optionally from a checkpoint or against an expected head), `AuditOperationRegistry` (frozen vocabulary with a registry hash), `AuditRetentionPolicy` (keep-forever default, host-supplied floors). |

## Providers stay outside this repository

Storage sinks, anchor sinks (git, time-stamp authority, file), the Postgres or SQLite
chain store, and the host wiring are not in this repository. A consumer implements
`IAnchorSink` and its own stores in its own modules.

## Build and test

Requires the .NET SDK version pinned in `global.json` (11.0.100 or a later feature band).

```sh
./build.sh
```

`build.sh` restores, builds in Release with warnings as errors, runs the tests, and verifies
formatting. No network service, database or hardware is needed.

## Design references

Code comments cite section numbers such as "doc 81" or "doc 85". Those numbers refer to the
design documents of the Bazaar platform (`codex-alchemist-dev/Bazaar`, `docs/design/`), which
is the program that drove this extraction. They are provenance, not a dependency.

## Licence

AGPL-3.0-only. See `LICENSE`.
