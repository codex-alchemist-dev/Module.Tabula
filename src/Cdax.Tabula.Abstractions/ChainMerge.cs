namespace Cdax.Tabula;

/// <summary>
/// Records that a device chain was joined to a server chain. The merge entry is an ordinary entry on the server chain whose
/// payload is the encoding of this record (<c>ChainMergeVerifier.Encode</c>), so the server chain's own hashing covers it.
/// </summary>
/// <param name="DeviceChain">The device's chain name.</param>
/// <param name="DeviceHeadSeq">Sequence number of the device chain head at the time of the merge.</param>
/// <param name="DeviceHeadHash">Hash of the device chain head at the time of the merge.</param>
public sealed record ChainMergeRecord(ChainId DeviceChain, long DeviceHeadSeq, byte[] DeviceHeadHash)
{
    /// <summary>The operation kind of a merge entry on the server chain.</summary>
    public const string OperationKind = "tabula.chain.merged";
}

/// <summary>Outcome of verifying a merge.</summary>
/// <param name="IsValid">True when the device history and the merge entry both check out.</param>
/// <param name="Reason">A short reason when invalid; empty when valid.</param>
public sealed record ChainMergeVerification(bool IsValid, string Reason)
{
    /// <summary>A passing result.</summary>
    public static ChainMergeVerification Ok { get; } = new(true, string.Empty);
}
