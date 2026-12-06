namespace Vipl.BookProof.Core;

/// <summary>How the pages of a print are placed on sheets (<c>imposition</c>, #462 and #419).</summary>
public enum PrintImpositionKind
{
    /// <summary>One page on each side of a sheet, in reading order.</summary>
    Sequential,

    /// <summary>Two pages beside each other on each side, in reading order; the sheets are not folded.</summary>
    TwoUp,

    /// <summary>One saddle-stitched booklet: every sheet is folded once and nested inside the one before it.</summary>
    Booklet,

    /// <summary>Signatures for sewn binding: booklets of a fixed count of pages, one after the other.</summary>
    Signatures
}

/// <summary>How a sheet is turned to print its back (<c>duplex</c>).</summary>
public enum PrintSheetDuplex
{
    Off, LongEdge, ShortEdge, Manual
}

/// <summary>
/// The sheet and binding settings of a print profile that imposition reads (#462), named after their settings:
/// <c>imposition</c> (with the pages of a signature for <c>signature-16</c> and <c>signature-32</c>), <c>duplex</c>, the
/// sheet from <c>sheetPaper</c> and <c>sheetOrientation</c>, <c>hardMargin</c> (the edge of the sheet a printer cannot
/// print), <c>bleed</c>, <c>creep</c> (how far the pages of the innermost sheet of a booklet move towards the fold) and
/// <c>cropMarks</c>. Lengths are micrometres, as in the paper catalog.
/// </summary>
public sealed record PrintImpositionSettings( PrintImpositionKind Kind, int SignaturePages, PrintSheetDuplex Duplex, long SheetWidthMicrometers, long SheetHeightMicrometers,
    long HardMarginMicrometers, long BleedMicrometers, long CreepMicrometers, bool CropMarks )
{
    private const string ImpositionKey = "imposition", DuplexKey = "duplex", SheetPaperKey = "sheetPaper", SheetOrientationKey = "sheetOrientation", HardMarginKey = "hardMargin", BleedKey = "bleed",
        CreepKey = "creep", CropMarksKey = "cropMarks";

    private const string Landscape = "landscape";
    private const int MicrometersPerMillimeter = 1000;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } = [ ImpositionKey, DuplexKey, SheetPaperKey, SheetOrientationKey, HardMarginKey, BleedKey, CreepKey, CropMarksKey ];

    /// <summary>The pages that stand beside each other on one side of a sheet.</summary>
    public int PagesAcross => Kind == PrintImpositionKind.Sequential ? 1 : 2;

    /// <summary>Whether the sheets are folded, so that the order of the pages depends on both sides of every sheet.</summary>
    public bool Folds => Kind is PrintImpositionKind.Booklet or PrintImpositionKind.Signatures;

    public static PrintImpositionSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var ( kind, signature ) = PrintProfiles.Value( profile, ImpositionKey ).Text switch
        {
            "2-up" => ( PrintImpositionKind.TwoUp, 0 ),
            "booklet" => ( PrintImpositionKind.Booklet, 0 ),
            "signature-16" => ( PrintImpositionKind.Signatures, 16 ),
            "signature-32" => ( PrintImpositionKind.Signatures, 32 ),
            _ => ( PrintImpositionKind.Sequential, 0 )
        };
        var duplex = PrintProfiles.Value( profile, DuplexKey ).Text switch
        {
            "off" => PrintSheetDuplex.Off,
            "short-edge" => PrintSheetDuplex.ShortEdge,
            "manual" => PrintSheetDuplex.Manual,
            _ => PrintSheetDuplex.LongEdge
        };
        var sheet = PrintPageSizes.Sheet( profile );
        var ( shortEdge, longEdge ) = ( Math.Min( sheet.WidthMicrometers, sheet.HeightMicrometers ), Math.Max( sheet.WidthMicrometers, sheet.HeightMicrometers ) );
        var landscape = PrintProfiles.Value( profile, SheetOrientationKey ).Text == Landscape;
        return new( kind,
            signature,
            duplex,
            landscape ? longEdge : shortEdge,
            landscape ? shortEdge : longEdge,
            Length( HardMarginKey ),
            Length( BleedKey ),
            Length( CreepKey ),
            PrintProfiles.Value( profile, CropMarksKey ).Flag );

        long Length( string key ) => ( long ) ( PrintProfiles.Value( profile, key ).Number * MicrometersPerMillimeter );
    }
}
