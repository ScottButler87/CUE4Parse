namespace CUE4Parse.MappingsProvider.Usmap;

/// <summary>
/// Controls whether <see cref="UsmapParser"/> attempts to recover from a struct-table entry
/// that fails to parse, instead of aborting the entire mappings file. Disabled by default:
/// recovery means silently discarding bytes based on a heuristic that has only been verified
/// against known corruption in specific shipped .usmap files, and there is real value in a
/// consumer who hasn't done that verification for their own file getting a loud, immediate
/// failure instead of an unverified "fix" - a crash is what actually surfaces the bug to someone
/// who can report or fix it upstream. Opt in only once you've confirmed recovery behaves
/// correctly for the specific file(s) you're working with; see <see cref="UsmapParser.RecoveredRegions"/>
/// to inspect exactly what got discarded.
/// </summary>
public sealed class UsmapRecoveryOptions
{
    /// <summary>
    /// If false (the default), a malformed struct entry aborts parsing immediately, matching
    /// standard (non-recovering) behavior. If true, <see cref="UsmapParser"/> attempts the
    /// resync-on-failure recovery described on this type.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// How many structs after a candidate resync point must also parse plausibly before that
    /// point is trusted. Higher values reduce the chance of locking onto a coincidentally
    /// plausible-looking but wrong resync point, at the cost of requiring more trailing data to
    /// be available (and intact) to validate against. Minimum effective value is 1.
    /// </summary>
    public int LookaheadStructCount { get; set; } = 2;

    /// <summary>
    /// Maximum number of bytes to scan forward past a failure point while searching for a valid
    /// resync point, before giving up and letting the original parse failure propagate.
    /// </summary>
    public int ScanWindow { get; set; } = 4096;

    /// <summary>
    /// If true, each <see cref="UsmapRecoveredRegion"/> also captures the raw bytes that were
    /// discarded (<see cref="UsmapRecoveredRegion.DiscardedBytes"/>), for forensic inspection.
    /// Off by default since most consumers only need to know *that* something was discarded, not
    /// its contents, and a badly corrupted file could produce many regions.
    /// </summary>
    public bool CaptureDiscardedBytes { get; set; }
}
