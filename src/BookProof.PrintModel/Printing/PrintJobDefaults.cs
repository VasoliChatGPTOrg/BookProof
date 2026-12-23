namespace Vipl.BookProof.PrintModel;

/// <summary>
/// What a print profile says of a job on a printer (#418): how many copies, and the sides of the paper. A profile for turning the paper by hand
/// prints one side at a time, in the order the imposition gives its sheets. The person who prints can change both for one job.
/// </summary>
public readonly record struct PrintJobDefaults( int Copies, PrinterSides Sides )
{
    private const string CopiesKey = "copies";

    public static ImmutableArray<string> SettingKeys { get; } = [ CopiesKey ];

    /// <summary>The bounds of the copies, as the settings registry states them.</summary>
    public static ( int Least, int Most ) CopyLimits { get; } = Limits();

    public static PrintJobDefaults Read( PrintProfile profile ) => new(
        ( int ) PrintProfiles.Value( profile, CopiesKey ).Number,
        PrintImpositionSettings.Read( profile ).Duplex switch
        {
            PrintSheetDuplex.LongEdge => PrinterSides.LongEdge,
            PrintSheetDuplex.ShortEdge => PrinterSides.ShortEdge,
            _ => PrinterSides.OneSided
        } );

    private static ( int, int ) Limits()
    {
        var copies = PrintSettingRegistry.Find( CopiesKey ) ?? throw new InvalidDataException( CopiesKey );
        return ( ( int ) copies.Minimum, ( int ) copies.Maximum );
    }
}
