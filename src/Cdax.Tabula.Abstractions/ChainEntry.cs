using Cdax.Core;

namespace Cdax.Tabula;

/// <summary>
/// One entry in a named hash chain. <see cref="Actor"/> is the principal that acted and, when one acted for another, the
/// principal it acted for. The hash covers every field here except <see cref="Hash"/> itself. It is computed over the
/// canonical <c>kind:id</c> text of each principal (see <c>Cdax.Tabula.ChainHasher</c>), so it equals the hash of the same
/// entry stored as text before principals were typed.
/// </summary>
/// <param name="Chain">The chain the entry belongs to.</param>
/// <param name="Seq">Position in the chain, starting at 1.</param>
/// <param name="Ts">When the entry was written. Hashed in UTC ticks.</param>
/// <param name="Actor">Who acted and, optionally, on whose behalf.</param>
/// <param name="Kind">The operation kind, in <c>module.noun.verb</c> form.</param>
/// <param name="Payload">The entry payload as text. The library hashes it as given.</param>
/// <param name="PrevHash">Hash of the previous entry, or 32 zero bytes for the first entry.</param>
/// <param name="Hash">Hash of this entry, as computed by the logic library (<c>Cdax.Tabula.ChainHasher</c>).</param>
public sealed record ChainEntry(
    ChainId Chain,
    long Seq,
    DateTimeOffset Ts,
    PrincipalAction Actor,
    string Kind,
    string Payload,
    byte[] PrevHash,
    byte[] Hash);

/// <summary>Why a chain failed verification.</summary>
public enum ChainFailure
{
    /// <summary>Sequence numbers are not consecutive.</summary>
    SequenceBroken,

    /// <summary>An entry's previous-hash does not match the hash before it.</summary>
    PrevHashMismatch,

    /// <summary>An entry's hash does not match its contents.</summary>
    HashMismatch,

    /// <summary>The chain ends at a different head than the expected one, so its tail was cut.</summary>
    HeadMismatch,

    /// <summary>An entry belongs to a different chain.</summary>
    WrongChain,
}

/// <summary>Result of verifying one chain.</summary>
/// <param name="Chain">The chain that was verified.</param>
/// <param name="IsValid">True when every check passed.</param>
/// <param name="Checked">Number of entries examined.</param>
/// <param name="FailedIndex">Position of the failing entry in the input list, or -1 when valid.</param>
/// <param name="FailedSeq">Sequence number of the failing entry, or 0 when valid.</param>
/// <param name="Failure">Why verification failed, or null when valid.</param>
public sealed record ChainVerification(ChainId Chain, bool IsValid, int Checked, int FailedIndex, long FailedSeq, ChainFailure? Failure)
{
    /// <summary>Builds a successful result.</summary>
    /// <param name="chain">The chain that was verified.</param>
    /// <param name="checkedCount">Number of entries examined.</param>
    public static ChainVerification Ok(ChainId chain, int checkedCount) => new(chain, true, checkedCount, -1, 0, null);

    /// <summary>Builds a failed result.</summary>
    /// <param name="chain">The chain that was verified.</param>
    /// <param name="index">Position of the failing entry in the input list.</param>
    /// <param name="seq">Sequence number of the failing entry.</param>
    /// <param name="failure">Why verification failed.</param>
    public static ChainVerification Fail(ChainId chain, int index, long seq, ChainFailure failure) =>
        new(chain, false, index, index, seq, failure);
}
