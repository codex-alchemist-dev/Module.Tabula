using System.Globalization;

namespace Cdax.Tabula;

/// <summary>
/// Encodes and verifies device-to-server chain merges. Device history is never rewritten: the device chain must verify from
/// genesis up to the recorded head, and the server chain must verify up to a merge entry that records exactly that head.
/// </summary>
public static class ChainMergeVerifier
{
    /// <summary>Encodes a merge record as a payload: sorted <c>key=value</c> pairs separated by <c>;</c>.</summary>
    /// <param name="record">The merge record.</param>
    public static string Encode(ChainMergeRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return $"device_chain={record.DeviceChain.Value};" +
               $"device_head_hash={Convert.ToHexStringLower(record.DeviceHeadHash)};" +
               $"device_head_seq={record.DeviceHeadSeq.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Decodes a merge payload. Returns false for anything that is not exactly a merge payload.</summary>
    /// <param name="payload">The payload text.</param>
    /// <param name="record">The decoded record, or null.</param>
    public static bool TryDecode(string payload, out ChainMergeRecord? record)
    {
        record = null;
        if (payload is null)
        {
            return false;
        }

        Dictionary<string, string> fields = new(StringComparer.Ordinal);
        foreach (string part in payload.Split(';'))
        {
            int eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0 || !fields.TryAdd(part[..eq], part[(eq + 1)..]))
            {
                return false;
            }
        }

        if (fields.Count != 3 ||
            !fields.TryGetValue("device_chain", out string? chainText) ||
            !fields.TryGetValue("device_head_hash", out string? hashText) ||
            !fields.TryGetValue("device_head_seq", out string? seqText))
        {
            return false;
        }

        if (!long.TryParse(seqText, NumberStyles.None, CultureInfo.InvariantCulture, out long seq) || seq < 1)
        {
            return false;
        }

        if (hashText.Length != ChainHasher.HashLength * 2 || !IsLowerHex(hashText))
        {
            return false;
        }

        try
        {
            record = new ChainMergeRecord(new ChainId(chainText), seq, Convert.FromHexString(hashText));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Verifies a merge. <paramref name="deviceEntries"/> is the whole device chain. <paramref name="serverEntries"/> is the
    /// server chain from genesis up to and including the merge entry at <paramref name="mergeSeq"/>.
    /// </summary>
    /// <param name="record">The merge record the server chain claims.</param>
    /// <param name="deviceEntries">The device chain, from its first entry.</param>
    /// <param name="serverEntries">The server chain, ending at the merge entry.</param>
    /// <param name="mergeSeq">Sequence number of the merge entry on the server chain.</param>
    public static ChainMergeVerification Verify(
        ChainMergeRecord record,
        IReadOnlyList<ChainEntry> deviceEntries,
        IReadOnlyList<ChainEntry> serverEntries,
        long mergeSeq)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(deviceEntries);
        ArgumentNullException.ThrowIfNull(serverEntries);

        if (deviceEntries.Count == 0 || deviceEntries[^1].Seq != record.DeviceHeadSeq)
        {
            return new ChainMergeVerification(false, "device head sequence differs from the merge record");
        }

        if (!ChainVerifier.Verify(record.DeviceChain, deviceEntries, record.DeviceHeadHash).IsValid)
        {
            return new ChainMergeVerification(false, "device chain does not verify up to the recorded head");
        }

        if (serverEntries.Count == 0)
        {
            return new ChainMergeVerification(false, "server chain is empty");
        }

        ChainId serverChain = serverEntries[0].Chain;
        if (!ChainVerifier.Verify(serverChain, serverEntries).IsValid)
        {
            return new ChainMergeVerification(false, "server chain does not verify");
        }

        ChainEntry merge = serverEntries[^1];
        if (merge.Seq != mergeSeq)
        {
            return new ChainMergeVerification(false, "merge entry is not the last entry checked");
        }

        if (merge.Kind != ChainMergeRecord.OperationKind || merge.Payload != Encode(record))
        {
            return new ChainMergeVerification(false, "merge entry does not record this device head");
        }

        return ChainMergeVerification.Ok;
    }

    private static bool IsLowerHex(string text)
    {
        foreach (char c in text)
        {
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}
