namespace CUE4Parse.MappingsProvider.Usmap;

public abstract class UsmapTypeMappingsProvider : AbstractTypeMappingsProvider
{
    public override TypeMappings? MappingsForGame { get; protected set; } = new();

    /// <summary>
    /// Controls resync-on-failure recovery for malformed struct-table entries. Null (the
    /// default) means recovery is off, matching standard non-recovering parser behavior - see
    /// <see cref="UsmapRecoveryOptions"/> for why that's the default rather than opt-out.
    /// </summary>
    public UsmapRecoveryOptions? RecoveryOptions { get; set; }

    /// <summary>Populated after <see cref="Load(string,System.StringComparer?)"/>/<see cref="Load(byte[],System.StringComparer?)"/>; see <see cref="UsmapParser.RecoveredRegions"/>.</summary>
    public IReadOnlyList<UsmapRecoveredRegion> RecoveredRegions { get; private set; } = Array.Empty<UsmapRecoveredRegion>();

    /// <summary>Populated after loading; see <see cref="UsmapParser.StructTableByteAccountingMismatch"/>.</summary>
    public bool StructTableByteAccountingMismatch { get; private set; }

    /// <summary>Populated after loading; see <see cref="UsmapParser.IncompleteStructRecovery"/>.</summary>
    public bool IncompleteStructRecovery { get; private set; }

    /// <summary>Populated after loading; see <see cref="UsmapParser.StructsRecovered"/>.</summary>
    public int StructsRecovered { get; private set; }

    public override void Load(string path, StringComparer? comparer = null)
    {
        var usmap = new UsmapParser(path, comparer: comparer, recoveryOptions: RecoveryOptions);
        MappingsForGame = usmap.Mappings;
        RecoveredRegions = usmap.RecoveredRegions;
        StructTableByteAccountingMismatch = usmap.StructTableByteAccountingMismatch;
        IncompleteStructRecovery = usmap.IncompleteStructRecovery;
        StructsRecovered = usmap.StructsRecovered;
    }

    public override void Load(byte[] bytes, StringComparer? comparer = null)
    {
        var usmap = new UsmapParser(bytes, comparer: comparer, recoveryOptions: RecoveryOptions);
        MappingsForGame = usmap.Mappings;
        RecoveredRegions = usmap.RecoveredRegions;
        StructTableByteAccountingMismatch = usmap.StructTableByteAccountingMismatch;
        IncompleteStructRecovery = usmap.IncompleteStructRecovery;
        StructsRecovered = usmap.StructsRecovered;
    }
}
