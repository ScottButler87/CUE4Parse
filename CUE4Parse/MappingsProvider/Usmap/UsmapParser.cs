using System.Text;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.UE4.Objects.Core.Serialization;
using CUE4Parse.UE4.Readers;
using CUE4Parse.UE4.Versions;

using CompMethod = CUE4Parse.Compression.CompressionMethod;

namespace CUE4Parse.MappingsProvider.Usmap;

public class UsmapParser
{
    private const ushort FileMagic = 0x30C4;
    public readonly TypeMappings? Mappings;
    public readonly EUsmapCompressionMethod CompressionMethod;
    public readonly EUsmapVersion Version;
    public readonly FPackageFileVersion PackageVersion;
    public readonly FCustomVersionContainer CustomVersions;
    public readonly uint NetCL;

    /// <summary>
    /// Regions of malformed struct-table data that were discarded during parsing. Always empty
    /// unless a <see cref="UsmapRecoveryOptions"/> with <see cref="UsmapRecoveryOptions.Enabled"/>
    /// set to true was passed in.
    /// </summary>
    public readonly IReadOnlyList<UsmapRecoveredRegion> RecoveredRegions = Array.Empty<UsmapRecoveredRegion>();

    /// <summary>
    /// True if, after parsing every declared struct (whether directly or via recovery), the
    /// reader's position didn't land exactly at the end of the struct-table data. A mismatch
    /// means something is still off even though every individual struct parse or resync
    /// appeared to succeed on its own - treat <see cref="Mappings"/> with extra suspicion if this
    /// is true. Only meaningful when recovery was enabled; false otherwise (a non-recovering
    /// parse either fully succeeds with the reader positioned correctly, or throws).
    /// </summary>
    public readonly bool StructTableByteAccountingMismatch;

    /// <summary>
    /// True if recovery had to give up before reaching the end of the struct table (no valid
    /// resync point was found within <see cref="UsmapRecoveryOptions.ScanWindow"/> bytes of some
    /// struct). When true, <see cref="Mappings"/> only contains the first <see cref="StructsRecovered"/>
    /// of the structs declared in the file - everything from that point to the end of the struct
    /// table was dropped rather than discarding the entire parse. Only meaningful when recovery
    /// was enabled; false otherwise (a non-recovering parse either fully succeeds or throws).
    /// </summary>
    public readonly bool IncompleteStructRecovery;

    /// <summary>
    /// How many of the struct table's declared structs were actually parsed (directly or via
    /// resync) before recovery stopped. Equal to the file's total declared struct count unless
    /// <see cref="IncompleteStructRecovery"/> is true. Only meaningful when recovery was enabled.
    /// </summary>
    public readonly int StructsRecovered;

    public UsmapParser(string path, string name = "An unnamed usmap", StringComparer? comparer = null, UsmapRecoveryOptions? recoveryOptions = null) : this(File.OpenRead(path), name, comparer, recoveryOptions) { }
    public UsmapParser(Stream data, string name = "An unnamed usmap", StringComparer? comparer = null, UsmapRecoveryOptions? recoveryOptions = null) : this(new FStreamArchive(name, data), comparer, recoveryOptions) { }
    public UsmapParser(byte[] data, string name = "An unnamed usmap", StringComparer? comparer = null, UsmapRecoveryOptions? recoveryOptions = null) : this(new FByteArchive(name, data), comparer, recoveryOptions) { }

    public UsmapParser(FArchive archive, StringComparer? comparer = null, UsmapRecoveryOptions? recoveryOptions = null)
    {
        if (archive.Length < 2)
            throw new ParserException("Usmap is empty");

        var magic = archive.Read<ushort>();
        if (magic != FileMagic)
            throw new ParserException("Usmap has invalid magic");

        Version = archive.Read<EUsmapVersion>();
        if (Version > EUsmapVersion.Latest)
            throw new ParserException($"Usmap has invalid version ({(byte) Version})");

        var Ar = new FUsmapReader(archive, Version);

        var bHasVersioning = Ar.Version >= EUsmapVersion.PackageVersioning && Ar.ReadBoolean();
        if (bHasVersioning)
        {
            PackageVersion = new FPackageFileVersion(Ar.Read<int>(), Ar.Read<int>());
            CustomVersions = new FCustomVersionContainer(Ar);
            NetCL = Ar.Read<uint>();
        }
        else
        {
            PackageVersion = default;
            CustomVersions = new FCustomVersionContainer();
            NetCL = 0;
        }

        CompressionMethod = Ar.Read<EUsmapCompressionMethod>();

        var compSize = Ar.Read<uint>();
        var decompSize = Ar.Read<uint>();

        var data = new byte[decompSize];

        if (CompressionMethod == EUsmapCompressionMethod.None)
        {
            if (compSize != decompSize)
                throw new ParserException("No compression: Compression size must be equal to decompression size");
            Ar.ReadExactly(data, 0, (int) compSize);
        }
        else
        {
            var method = CompressionMethod switch
            {
                EUsmapCompressionMethod.Oodle => CompMethod.Oodle,
                EUsmapCompressionMethod.Brotli => CompMethod.Brotli,
                EUsmapCompressionMethod.ZStandard => CompMethod.Zstd,
                _ => CompMethod.Unknown
            };
            var compressed = Ar.ReadBytes((int) compSize);
            Compression.Compression.Decompress(compressed, data, method, Ar);
        }

        Ar = new FUsmapReader(new FByteArchive(Ar.Name, data), Ar.Version);
        var nameSize = Ar.Read<uint>();
        var nameLut = new List<string>((int) nameSize);
        for (var i = 0; i < nameSize; i++)
        {
            var nameLength = Ar.Version >= EUsmapVersion.LongFName ? Ar.Read<ushort>() : Ar.Read<byte>();
            nameLut.Add(Encoding.UTF8.GetString(Ar.ReadBytes(nameLength)));
        }

        var enumCount = Ar.Read<uint>();
        var enums = new Dictionary<string, Dictionary<long, string>>((int) enumCount);
        for (var i = 0; i < enumCount; i++)
        {
            var enumName = Ar.ReadName(nameLut)!;

            var enumNamesSize = Ar.Version >= EUsmapVersion.LargeEnums ? Ar.Read<ushort>() : Ar.Read<byte>();
            var enumNames = new Dictionary<long, string>(enumNamesSize);

            if (Ar.Version >= EUsmapVersion.ExplicitEnumValues)
            {
                for (var j = 0; j < enumNamesSize; j++)
                {
                    var value = Ar.Read<ulong>();
                    var name = Ar.ReadName(nameLut)!;
                    enumNames[(long)value] = name;
                }
            }
            else
            {
                for (var j = 0; j < enumNamesSize; j++)
                {
                    var value = Ar.ReadName(nameLut)!;
                    enumNames[j] = value;
                }
            }

            // Some companies man... Their duplicated enums, even with different values, have to be ignored.
            enums.TryAdd(enumName, enumNames);
        }

        var structCount = Ar.Read<uint>();
        var structs = new Dictionary<string, Struct>(comparer ?? StringComparer.OrdinalIgnoreCase);

        var mappings = new TypeMappings(structs, enums);

        if (recoveryOptions is { Enabled: true })
        {
            // Some shipped .usmap files contain a struct whose encoded byte length doesn't match
            // what any known usmap writer (Dumper-7, UAssetAPI, jmap) - or this parser - agree the
            // format should produce (observed: Satisfactory 1.2's FactoryGame.usmap, on several of
            // the engine's own reflection/serialization QA test classes using OptionalProperty).
            // Cross-checked against real .usmap files from other UE5.6/5.7 games where the exact
            // same property shapes parse cleanly: this is generator-side corruption in whatever
            // tool produced those specific files, not a gap in this format or parser.
            //
            // This is opt-in and off by default (see UsmapRecoveryOptions) precisely because it's
            // only been verified against known-corrupt files, not files in general: a caller who
            // hasn't done that verification for their own file is better served by the loud
            // failure below (the default), since that's what actually surfaces a bug to someone
            // who can report or fix it - a silent "recovery" that happens to be wrong is worse
            // than a crash, not better.
            var recovered = new List<UsmapRecoveredRegion>();
            var lookaheadCount = Math.Max(1, recoveryOptions.LookaheadStructCount);
            var scanWindow = Math.Max(1, recoveryOptions.ScanWindow);

            var lastGoodStructName = "<none - first struct in file>";
            for (var i = 0; i < structCount; i++)
            {
                var startPos = Ar.Position;
                if (TryParseStructWithLookahead(mappings, Ar, nameLut, lookaheadCount, out var s))
                {
                    structs[s!.Name] = s;
                    lastGoodStructName = s.Name;
                    continue;
                }

                var recoveredThisStruct = false;
                for (var skip = 1; skip <= scanWindow; skip++)
                {
                    Ar.Position = startPos + skip;
                    if (!TryParseStructWithLookahead(mappings, Ar, nameLut, lookaheadCount, out s))
                        continue;

                    var endPos = Ar.Position;

                    // A slightly larger skip that *also* looks plausible means this resync point
                    // wasn't actually uniquely determined - worth flagging rather than silently
                    // presenting it with the same confidence as an unambiguous recovery.
                    var ambiguous = false;
                    for (var altSkip = skip + 1; altSkip <= skip + lookaheadCount * 8 && altSkip <= scanWindow; altSkip++)
                    {
                        Ar.Position = startPos + altSkip;
                        if (!TryParseStructWithLookahead(mappings, Ar, nameLut, lookaheadCount, out _))
                            continue;
                        ambiguous = true;
                        break;
                    }

                    byte[]? discardedBytes = null;
                    if (recoveryOptions.CaptureDiscardedBytes)
                    {
                        discardedBytes = new byte[skip];
                        var curPos = Ar.Position;
                        Ar.Position = startPos;
                        Ar.Read(discardedBytes, 0, skip);
                        Ar.Position = curPos;
                    }

                    Ar.Position = endPos;
                    Console.Error.WriteLine($"[Usmap] Warning: corrupt struct data at offset {startPos}; discarded {skip} byte(s), resynced at struct '{s!.Name}'{(ambiguous ? " (ambiguous resync point)" : "")}.");

                    recovered.Add(new UsmapRecoveredRegion
                    {
                        Offset = startPos,
                        BytesDiscarded = skip,
                        PrecedingStructName = lastGoodStructName,
                        RecoveredStructName = s.Name,
                        AmbiguousResync = ambiguous,
                        DiscardedBytes = discardedBytes,
                    });

                    structs[s.Name] = s;
                    lastGoodStructName = s.Name;
                    recoveredThisStruct = true;
                    break;
                }

                if (recoveredThisStruct)
                    continue;

                // No resync point found anywhere in the scan window. Stop here rather than
                // throwing: the exception would propagate out of this constructor and discard
                // every struct already parsed or recovered so far, even though - as observed on
                // real files - the unrecoverable region can be a small, unrelated tail section
                // (e.g. the undocumented module/package table) while everything a caller actually
                // wants (game-relevant structs) parsed fine. Losing all of that to save one struct
                // is the wrong trade-off; report the gap honestly instead via
                // IncompleteStructRecovery/StructsRecovered so callers can decide how to react.
                Ar.Position = startPos;
                IncompleteStructRecovery = true;
                StructsRecovered = i;
                Console.Error.WriteLine($"[Usmap] Warning: giving up on struct-table recovery at struct {i} of {structCount} (offset {startPos}); no valid resync point found within {scanWindow} byte(s). Stopping with partial mappings ({i} of {structCount} structs).");
                break;
            }

            if (!IncompleteStructRecovery)
                StructsRecovered = (int) structCount;

            RecoveredRegions = recovered;
            StructTableByteAccountingMismatch = !IncompleteStructRecovery && Ar.Position != Ar.Length;
        }
        else
        {
            for (var i = 0; i < structCount; i++)
            {
                var s = UsmapProperties.ParseStruct(mappings, Ar, nameLut);
                structs[s.Name] = s;
            }
        }

        Mappings = mappings;
        archive.Dispose();
    }

    private static bool LooksLikeStructName(string name) =>
        // No legitimate struct/class in the actual struct table is ever named like a package
        // path. Some shipped .usmap files have a distinct, undocumented section after the struct
        // table (observed: a module/package dependency table, using the same [name, name, u16,
        // u16] record shape as a zero-property struct) that this parser doesn't otherwise know
        // how to recognize as a different kind of data - this filter keeps resync recovery from
        // wandering into it and mistaking real module entries for struct entries.
        !name.StartsWith('/');

    private static bool TryParseStructWithLookahead(TypeMappings mappings, FUsmapReader Ar, List<string> nameLut, int lookaheadCount, out Struct? result)
    {
        var pos = Ar.Position;
        try
        {
            var s = UsmapProperties.ParseStruct(mappings, Ar, nameLut);
            if (string.IsNullOrEmpty(s.Name) || !LooksLikeStructName(s.Name) || s.PropertyCount is < 0 or > 20000)
            {
                result = null;
                Ar.Position = pos;
                return false;
            }

            // Confirm alignment is really correct by also test-parsing whatever comes next - one
            // or more further structs (however many the caller asked for), or nothing if we're at
            // the end of the buffer.
            var afterFirst = Ar.Position;
            for (var i = 0; i < lookaheadCount && Ar.Position < Ar.Length; i++)
            {
                try
                {
                    var next = UsmapProperties.ParseStruct(mappings, Ar, nameLut);
                    if (string.IsNullOrEmpty(next.Name) || !LooksLikeStructName(next.Name) || next.PropertyCount is < 0 or > 20000)
                    {
                        result = null;
                        Ar.Position = pos;
                        return false;
                    }
                }
                catch
                {
                    result = null;
                    Ar.Position = pos;
                    return false;
                }
            }

            Ar.Position = afterFirst;
            result = s;
            return true;
        }
        catch
        {
            result = null;
            Ar.Position = pos;
            return false;
        }
    }
}
