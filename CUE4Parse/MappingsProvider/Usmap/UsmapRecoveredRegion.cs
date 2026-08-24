namespace CUE4Parse.MappingsProvider.Usmap;

/// <summary>
/// One region of malformed struct-table data that <see cref="UsmapParser"/> discarded while
/// recovering from a parse failure. Only ever populated when recovery was explicitly enabled via
/// <see cref="UsmapRecoveryOptions"/> - see <see cref="UsmapParser.RecoveredRegions"/>.
/// </summary>
public sealed class UsmapRecoveredRegion
{
    /// <summary>Byte offset, into the decompressed struct-table section, where the malformed data begins.</summary>
    public required long Offset { get; init; }

    /// <summary>How many bytes were discarded before parsing could resume.</summary>
    public required int BytesDiscarded { get; init; }

    /// <summary>
    /// Name of the last struct that parsed successfully before this region. The malformed data
    /// itself usually belongs to the struct declared immediately after this one, not to this one.
    /// </summary>
    public required string PrecedingStructName { get; init; }

    /// <summary>Name of the first struct that parsed successfully again after this region.</summary>
    public required string RecoveredStructName { get; init; }

    /// <summary>
    /// True if a different (larger) number of discarded bytes would *also* have looked like a
    /// valid resync point within the same struct's search window. When true, the chosen resync
    /// point is the smallest one that passed validation, but it wasn't uniquely determined -
    /// treat <see cref="RecoveredStructName"/> and everything after it with extra suspicion.
    /// </summary>
    public bool AmbiguousResync { get; init; }

    /// <summary>
    /// The raw discarded bytes, if <see cref="UsmapRecoveryOptions.CaptureDiscardedBytes"/> was
    /// set; otherwise null.
    /// </summary>
    public byte[]? DiscardedBytes { get; init; }
}
