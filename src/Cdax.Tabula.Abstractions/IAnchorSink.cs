namespace Cdax.Tabula;

/// <summary>
/// A chain head to publish outside the machine: enough for a verifier to detect a chain cut short at the tail.
/// </summary>
/// <param name="Chain">The chain the head belongs to.</param>
/// <param name="Seq">Sequence number of the head entry.</param>
/// <param name="HeadHash">Hash of the head entry.</param>
/// <param name="At">When the checkpoint was taken.</param>
public sealed record AnchorCheckpoint(ChainId Chain, long Seq, byte[] HeadHash, DateTimeOffset At);

/// <summary>
/// Destination for chain checkpoints (a git repository, an RFC 3161 time-stamp authority, a file). Implementations are
/// provider modules in the host, never in this library.
/// </summary>
public interface IAnchorSink
{
    /// <summary>Stable name of the sink, for reports.</summary>
    string Name { get; }

    /// <summary>Publishes the checkpoint. Completes when the sink has accepted it.</summary>
    /// <param name="checkpoint">The head to publish.</param>
    /// <param name="ct">Cancels the publish.</param>
    Task AnchorAsync(AnchorCheckpoint checkpoint, CancellationToken ct = default);
}
