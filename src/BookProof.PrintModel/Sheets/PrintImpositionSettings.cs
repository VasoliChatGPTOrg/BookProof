namespace Vipl.BookProof.PrintModel;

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
    Signatures,

    /// <summary>A grid of pages on each side, in reading order, as many across and down as the profile states (#597); the sheets are not folded.</summary>
    Grid
}

/// <summary>How a sheet is turned to print its back (<c>duplex</c>).</summary>
public enum PrintSheetDuplex
{
    Off, LongEdge, ShortEdge, Manual
}

/// <summary>How large the pages stand on a sheet (<c>sheetScale</c>, #419: "actual size/fit policy").</summary>
public enum PrintSheetScaling
{
    /// <summary>The pages keep their own size; a sheet too small for them is a problem.</summary>
    ActualSize,

    /// <summary>The pages are scaled evenly, up or down, as far as they and their bleed fit the area the printer can print.</summary>
    Fit
}

/// <summary>
/// The printer calibration of a profile (#597), in micrometres: how far each side of a sheet is moved, as the printer
/// prints it, to make up for where the printer actually puts it. Positive values move right and down.
/// </summary>
public readonly record struct PrintSheetOffsets( long FrontX, long FrontY, long BackX, long BackY )
{
    /// <summary>The offset of the front or of the back.</summary>
    public ( long X, long Y ) Of( bool back ) => back ? ( BackX, BackY ) : ( FrontX, FrontY );

    /// <summary>The largest distance either side is moved across and down, which the printable area must allow for.</summary>
    public ( long X, long Y ) Largest => ( Math.Max( Math.Abs( FrontX ), Math.Abs( BackX ) ), Math.Max( Math.Abs( FrontY ), Math.Abs( BackY ) ) );
}

/// <summary>
/// The sheet and binding settings of a print profile that imposition reads (#462), named after their settings:
/// <c>imposition</c> (with the pages of a signature for <c>signature-16</c> and <c>signature-32</c>), <c>duplex</c>, the
/// sheet from <c>sheetPaper</c> and <c>sheetOrientation</c>, <c>hardMargin</c> (the edge of the sheet a printer cannot
/// print), <c>bleed</c>, <c>creep</c> (how far the pages of the innermost sheet of a booklet move towards the fold) and
/// <c>cropMarks</c>. Lengths are micrometres, as in the paper catalog.
/// Issue #597 adds a signature of a stated count of pages (<c>signature-custom</c> with <c>signaturePages</c>), a grid
/// of pages (<c>n-up</c> with <c>gridColumns</c> and <c>gridRows</c>), the binding edge of the book (<c>binding</c>,
/// which also places its margins) and the printer calibration (<c>frontOffsetX</c>, <c>frontOffsetY</c>,
/// <c>backOffsetX</c>, <c>backOffsetY</c>). Issue #419 adds the size the pages are printed at (<c>sheetScale</c>); only a
/// profile that asks for it has its pages scaled.
/// </summary>
public sealed record PrintImpositionSettings( PrintImpositionKind Kind,
    int SignaturePages,
    PrintSheetDuplex Duplex,
    long SheetWidthMicrometers,
    long SheetHeightMicrometers,
    long HardMarginMicrometers,
    long BleedMicrometers,
    long CreepMicrometers,
    bool CropMarks,
    int GridColumns = 1,
    int GridRows = 1,
    bool BoundRight = false,
    PrintSheetOffsets Offsets = default,
    PrintSheetScaling Scaling = PrintSheetScaling.ActualSize )
{
    /// <summary>The length of a crop or fold mark and its distance from the bleed of the block it marks: 5 mm and 2 mm. A mark is not scaled with the pages.</summary>
    public const long MarkLengthMicrometers = 5_000, MarkGapMicrometers = 2_000;

    private const string ImpositionKey = "imposition", DuplexKey = "duplex", SheetPaperKey = "sheetPaper", HardMarginKey = "hardMargin", BleedKey = "bleed",
        CreepKey = "creep", CropMarksKey = "cropMarks", SignaturePagesKey = "signaturePages", GridColumnsKey = "gridColumns", GridRowsKey = "gridRows", BindingKey = "binding",
        FrontOffsetXKey = "frontOffsetX", FrontOffsetYKey = "frontOffsetY", BackOffsetXKey = "backOffsetX", BackOffsetYKey = "backOffsetY",
        SheetScaleKey = "sheetScale";

    /// <summary>The setting that says how the press sheet lies.</summary>
    internal const string SheetOrientationKey = "sheetOrientation";

    private const string FitToSheet = "fit";
    private const int MicrometersPerMillimeter = 1000;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
    [
        ImpositionKey, DuplexKey, SheetPaperKey, SheetOrientationKey, HardMarginKey, BleedKey, CreepKey, CropMarksKey, SignaturePagesKey, GridColumnsKey, GridRowsKey, BindingKey,
        FrontOffsetXKey, FrontOffsetYKey, BackOffsetXKey, BackOffsetYKey, SheetScaleKey
    ];

    /// <summary>The pages that stand beside each other on one side of a sheet.</summary>
    public int PagesAcross => Kind switch
    {
        PrintImpositionKind.Sequential => 1,
        PrintImpositionKind.Grid => GridColumns,
        _ => 2
    };

    /// <summary>The rows of pages on one side of a sheet.</summary>
    public int PagesDown => Kind == PrintImpositionKind.Grid ? GridRows : 1;

    /// <summary>The pages on one side of a sheet.</summary>
    public int PagesPerSide => PagesAcross * PagesDown;

    /// <summary>Whether the sheets are folded, so that the order of the pages depends on both sides of every sheet.</summary>
    public bool Folds => Kind is PrintImpositionKind.Booklet or PrintImpositionKind.Signatures;

    /// <summary>
    /// The space between pages beside or below each other on an unfolded sheet, which is cut between them: the bleed of
    /// both, so that each page keeps its own (#597). The pages of a folded sheet meet at the fold.
    /// </summary>
    public long GutterMicrometers => Folds ? 0 : 2 * BleedMicrometers;

    public static PrintImpositionSettings Read( PrintProfile profile )
    {
        ArgumentNullException.ThrowIfNull( profile );

        var ( kind, signature ) = PrintProfiles.Value( profile, ImpositionKey ).Text switch
        {
            "2-up" => ( PrintImpositionKind.TwoUp, 0 ),
            "booklet" => ( PrintImpositionKind.Booklet, 0 ),
            "signature-16" => ( PrintImpositionKind.Signatures, 16 ),
            "signature-32" => ( PrintImpositionKind.Signatures, 32 ),
            "signature-custom" => ( PrintImpositionKind.Signatures, Whole( SignaturePagesKey ) ),
            "n-up" => ( PrintImpositionKind.Grid, 0 ),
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
        var landscape = PrintPageSizes.IsLandscape( PrintProfiles.Value( profile, SheetOrientationKey ) );
        var grid = kind == PrintImpositionKind.Grid;
        return new( kind,
            signature,
            duplex,
            landscape ? longEdge : shortEdge,
            landscape ? shortEdge : longEdge,
            Length( HardMarginKey ),
            Length( BleedKey ),
            Length( CreepKey ),
            PrintProfiles.Value( profile, CropMarksKey ).Flag,
            grid ? Math.Max( Whole( GridColumnsKey ), 1 ) : 1,
            grid ? Math.Max( Whole( GridRowsKey ), 1 ) : 1,
            PrintMargins.BoundRight( profile ),
            new( Length( FrontOffsetXKey ), Length( FrontOffsetYKey ), Length( BackOffsetXKey ), Length( BackOffsetYKey ) ),
            PrintProfiles.Value( profile, SheetScaleKey ).Text == FitToSheet ? PrintSheetScaling.Fit : PrintSheetScaling.ActualSize );

        long Length( string key ) => ( long ) ( PrintProfiles.Value( profile, key ).Number * MicrometersPerMillimeter );

        // A count of pages that is not whole is taken up to the next whole page, so that a stated part is never dropped.
        int Whole( string key ) => ( int ) Math.Ceiling( PrintProfiles.Value( profile, key ).Number );
    }
}
