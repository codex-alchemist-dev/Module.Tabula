using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Cdax.Core;

namespace Cdax.Tabula;

/// <summary>
/// Canonical hashing and appending for named chains. Pure: no I/O, no storage. The hash is SHA-256 over a domain string
/// and length-prefixed fields, so no two different field tuples share an encoding. The chain id is part of the hash, so an
/// entry cannot be moved between chains.
/// </summary>
/// <example>
/// <code>
/// ChainEntry first = ChainHasher.Append(ChainId.Default, head: null, DateTimeOffset.UtcNow,
///     new PrincipalAction(Principal.User("42")), kind: "notes.note.saved", payload: "{}");
/// ChainEntry second = ChainHasher.Append(ChainId.Default, first, DateTimeOffset.UtcNow,
///     new PrincipalAction(Principal.User("42")), "notes.note.deleted", "{}");
/// </code>
/// </example>
public static class ChainHasher
{
    /// <summary>Signing and hashing domain for new chains. A host with older history passes its own domain.</summary>
    public const string DefaultDomain = "cdax.tabula.entry.v1";

    /// <summary>Length of every hash, in bytes.</summary>
    public const int HashLength = 32;

    /// <summary>Returns the <c>PrevHash</c> of the first entry in any chain. A new array on every call.</summary>
    public static byte[] GenesisHash() => new byte[HashLength];

    /// <summary>Builds the next entry after <paramref name="head"/>. Seq is head.Seq + 1, or 1 for an empty chain.</summary>
    /// <param name="chain">The chain to append to.</param>
    /// <param name="head">The current head, or null for an empty chain.</param>
    /// <param name="ts">When the entry is written.</param>
    /// <param name="actor">Who acted and, optionally, on whose behalf.</param>
    /// <param name="kind">The operation kind.</param>
    /// <param name="payload">The payload text.</param>
    /// <param name="domain">The hashing domain. Must match the domain used to verify the chain.</param>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="head"/> belongs to another chain.</exception>
    public static ChainEntry Append(
        ChainId chain,
        ChainEntry? head,
        DateTimeOffset ts,
        PrincipalAction actor,
        string kind,
        string payload,
        string domain = DefaultDomain)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(payload);
        if (head is not null && head.Chain != chain)
        {
            throw new ArgumentException("Head belongs to a different chain.", nameof(head));
        }

        long seq = head is null ? 1 : head.Seq + 1;
        byte[] prev = head is null ? GenesisHash() : head.Hash;
        byte[] hash = ComputeHash(chain, seq, ts, actor, kind, payload, prev, domain);
        return new ChainEntry(chain, seq, ts, actor, kind, payload, prev, hash);
    }

    /// <summary>Recomputes the hash an entry should carry.</summary>
    /// <param name="entry">The entry to hash.</param>
    /// <param name="domain">The hashing domain.</param>
    public static byte[] ComputeHash(ChainEntry entry, string domain = DefaultDomain)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return ComputeHash(entry.Chain, entry.Seq, entry.Ts, entry.Actor, entry.Kind, entry.Payload, entry.PrevHash, domain);
    }

    /// <summary>Computes the hash of one entry's fields from typed principals.</summary>
    /// <remarks>Hashes the canonical <c>kind:id</c> text of <paramref name="actor"/> and its on-behalf-of principal, so the result
    /// equals the text overload given the same text. The hash format and domain are unchanged by typing the principals.</remarks>
    /// <param name="chain">The chain the entry belongs to.</param>
    /// <param name="seq">The entry's sequence number.</param>
    /// <param name="ts">The entry's timestamp. Hashed in UTC ticks.</param>
    /// <param name="actor">Who acted and, optionally, on whose behalf.</param>
    /// <param name="kind">The operation kind.</param>
    /// <param name="payload">The payload text.</param>
    /// <param name="prevHash">The previous entry's hash.</param>
    /// <param name="domain">The hashing domain.</param>
    public static byte[] ComputeHash(
        ChainId chain,
        long seq,
        DateTimeOffset ts,
        PrincipalAction actor,
        string kind,
        string payload,
        byte[] prevHash,
        string domain = DefaultDomain)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return ComputeHash(chain, seq, ts, actor.Actor.ToString(), actor.OnBehalfOf?.ToString(), kind, payload, prevHash, domain);
    }

    /// <summary>Computes the hash of one entry's fields from principal text. Compatibility path: lets a host verify stored rows whose actor text is not a valid principal.</summary>
    /// <param name="chain">The chain the entry belongs to.</param>
    /// <param name="seq">The entry's sequence number.</param>
    /// <param name="ts">The entry's timestamp. Hashed in UTC ticks.</param>
    /// <param name="actor">Canonical principal text of the actor.</param>
    /// <param name="onBehalfOf">Principal text of the delegate, or null.</param>
    /// <param name="kind">The operation kind.</param>
    /// <param name="payload">The payload text.</param>
    /// <param name="prevHash">The previous entry's hash.</param>
    /// <param name="domain">The hashing domain.</param>
    public static byte[] ComputeHash(
        ChainId chain,
        long seq,
        DateTimeOffset ts,
        string actor,
        string? onBehalfOf,
        string kind,
        string payload,
        byte[] prevHash,
        string domain = DefaultDomain)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(prevHash);
        ArgumentNullException.ThrowIfNull(domain);

        using MemoryStream stream = new();
        Span<byte> number = stackalloc byte[8];

        WriteField(stream, domain);
        WriteField(stream, chain.Value);
        BinaryPrimitives.WriteInt64BigEndian(number, seq);
        stream.Write(number);
        BinaryPrimitives.WriteInt64BigEndian(number, ts.ToUniversalTime().UtcTicks);
        stream.Write(number);
        WriteField(stream, actor);

        // A presence byte keeps "no delegate" distinct from an empty-string delegate.
        stream.WriteByte(onBehalfOf is null ? (byte)0 : (byte)1);
        if (onBehalfOf is not null)
        {
            WriteField(stream, onBehalfOf);
        }

        WriteField(stream, kind);
        WriteField(stream, payload);
        WriteField(stream, prevHash);

        return SHA256.HashData(stream.ToArray());
    }

    private static void WriteField(MemoryStream stream, string value) => WriteField(stream, Encoding.UTF8.GetBytes(value));

    private static void WriteField(MemoryStream stream, byte[] value)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, value.Length);
        stream.Write(length);
        stream.Write(value);
    }
}
