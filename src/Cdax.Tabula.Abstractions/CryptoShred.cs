namespace Cdax.Tabula;

/// <summary>
/// Destroys the key of one encryption epoch. Encryption and key storage are host-side providers; this library never holds a key.
/// </summary>
public interface IKeyShredder
{
    /// <summary>Destroys the key for an epoch. Returns true only when the key is confirmed gone.</summary>
    /// <param name="keyEpoch">The epoch id, matching <c>^[a-z0-9][a-z0-9._-]{0,63}$</c>.</param>
    /// <param name="ct">Cancels the operation.</param>
    Task<bool> DestroyEpochAsync(string keyEpoch, CancellationToken ct = default);
}

/// <summary>
/// Record written after an epoch key is destroyed. Its payload is the encoding in <c>CryptoShred.Encode</c>, and its kind is
/// <see cref="OperationKind"/>.
/// </summary>
/// <param name="KeyEpoch">The epoch whose key was destroyed.</param>
/// <param name="Chain">The chain whose rows were shredded.</param>
/// <param name="Class">The audit class the shredded rows belong to.</param>
/// <param name="FirstSeq">First sequence number covered by the shred.</param>
/// <param name="LastSeq">Last sequence number covered by the shred.</param>
/// <param name="Horizon">The retention cutoff the shred used.</param>
/// <param name="ReasonLabel">Slug stating why the shred ran.</param>
public sealed record ShredRecord(
    string KeyEpoch,
    ChainId Chain,
    AuditClass Class,
    long FirstSeq,
    long LastSeq,
    DateTimeOffset Horizon,
    string ReasonLabel)
{
    /// <summary>The operation kind of a shred entry.</summary>
    public const string OperationKind = "tabula.retention.shredded";
}
