namespace Vipl.BookProof.Core;

/// <summary>Why a plan cannot be printed as the profile states it.</summary>
public enum PrintImpositionProblem
{
    /// <summary>The pages beside each other, at their own size with bleed, are larger than the printable area of the sheet. Nothing is scaled to make them fit.</summary>
    PagesDoNotFitSheet,

    /// <summary>Folded sheets need both of their sides, but the profile prints one side only.</summary>
    FoldedSheetsNeedBothSides
}

/// <summary>
/// One side of a sheet: the sheet it belongs to, whether it is the back, the pages on it from left to right by their
/// zero-based position in the book (null for a blank), whether the side is turned by half a turn so that it reads upright
/// once the sheet is turned over, and how far its pages move towards the fold.
/// </summary>
public sealed record PrintSheetSide( int Sheet, bool Back, ImmutableArray<int?> Pages, bool Rotated, long CreepMicrometers );

/// <summary>
/// What the pages beside each other need of a sheet and what its printable area offers (#591), in micrometres: the pages
/// across at their own size with the bleed around the block, against the sheet less its hard margins. A sheet that does
/// not fit them is a problem, never a reason to scale them.
/// </summary>
public readonly record struct PrintSheetFit( int PagesAcross, long NeededWidth, long NeededHeight, long PrintableWidth, long PrintableHeight )
{
    public bool Fits => NeededWidth <= PrintableWidth && NeededHeight <= PrintableHeight;

    /// <param name="settings">The sheet and binding settings.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    public static PrintSheetFit Of( PrintImpositionSettings settings, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( settings );
        return new( settings.PagesAcross,
            settings.PagesAcross * pageWidthMicrometers + 2 * settings.BleedMicrometers,
            pageHeightMicrometers + 2 * settings.BleedMicrometers,
            settings.SheetWidthMicrometers - 2 * settings.HardMarginMicrometers,
            settings.SheetHeightMicrometers - 2 * settings.HardMarginMicrometers );
    }
}

/// <summary>Where a page stands on its side of a sheet: its top-left corner from the top-left corner of the sheet, before the side is turned.</summary>
public readonly record struct PrintPagePlace( long LeftMicrometers, long TopMicrometers );

/// <summary>
/// The sheets of a print (#462, #419): which page stands where on which side, worked out from the count of pages and the
/// settings alone, so that the logical pages and the profile never change.
/// <list type="bullet">
/// <item>Every page of the book stands on exactly one side; a blank fills what the sheets have beyond the pages.</item>
/// <item>A booklet pads the book to a multiple of four pages. Sheet <c>i</c> of <c>n</c> carries, outside, the pages
/// <c>4n − 1 − 2i</c> and <c>2i</c> and, inside, <c>2i + 1</c> and <c>4n − 2 − 2i</c>, so the folded and nested sheets
/// read in order. Signatures are booklets of the stated count of pages one after the other; the last holds what
/// remains.</item>
/// <item>The sides are listed in the order they are printed: front and back of each sheet in turn, or, for manual
/// duplex, every front and then every back.</item>
/// <item>The back is turned by half a turn where the sheet is turned over its upper edge: a long-edge turn of a
/// landscape sheet or a short-edge turn of a portrait one.</item>
/// <item>Creep grows evenly from nothing on the outermost sheet of a booklet to the stated length on the innermost.</item>
/// <item>Pages keep their size. They are centred on the sheet as one block; a sheet too small for them is a problem,
/// never a reason to scale.</item>
/// </list>
/// </summary>
public sealed record PrintImpositionPlan( PrintImpositionSettings Settings, ImmutableArray<PrintSheetSide> Sides, int SheetCount, ImmutableArray<PrintImpositionProblem> Problems )
{
    /// <summary>The count of pages a folded sheet carries.</summary>
    private const int PagesPerFoldedSheet = 4;

    /// <param name="pageCount">The count of pages of the book's layout.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    /// <param name="settings">The sheet and binding settings.</param>
    public static PrintImpositionPlan Create( int pageCount, long pageWidthMicrometers, long pageHeightMicrometers, PrintImpositionSettings settings )
    {
        ArgumentOutOfRangeException.ThrowIfNegative( pageCount );
        ArgumentNullException.ThrowIfNull( settings );
        var landscape = settings.SheetWidthMicrometers > settings.SheetHeightMicrometers;
        var rotatesBack = settings.Duplex == PrintSheetDuplex.LongEdge ? landscape : settings.Duplex == PrintSheetDuplex.ShortEdge && !landscape;
        var bothSides = settings.Duplex != PrintSheetDuplex.Off;
        var sheets = settings.Folds ? Folded( pageCount, settings ) : Flat( pageCount, settings.PagesAcross, bothSides );
        var sides = sheets.SelectMany( ( sheet, index ) => new[]
        {
            new PrintSheetSide( index, false, sheet.Front, false, sheet.Creep ),
            sheet.Back is { } back ? new PrintSheetSide( index, true, back, rotatesBack, sheet.Creep ) : null
        } ).OfType<PrintSheetSide>();
        if ( settings.Duplex == PrintSheetDuplex.Manual )
        {
            sides = sides.OrderBy( side => side.Back ).ThenBy( side => side.Sheet );
        }

        var problems = ImmutableArray.CreateBuilder<PrintImpositionProblem>();
        if ( !PrintSheetFit.Of( settings, pageWidthMicrometers, pageHeightMicrometers ).Fits )
        {
            problems.Add( PrintImpositionProblem.PagesDoNotFitSheet );
        }

        if ( settings.Folds && !bothSides )
        {
            problems.Add( PrintImpositionProblem.FoldedSheetsNeedBothSides );
        }

        return new( settings, [ .. sides ], sheets.Count, problems.ToImmutable() );
    }

    /// <summary>Where the page in a position of a side stands on the sheet, at its own size, moved towards the fold by the creep of the side.</summary>
    /// <param name="side">The side of the sheet.</param>
    /// <param name="position">The position of the page on the side, from the left.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    public PrintPagePlace Place( PrintSheetSide side, int position, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( side );
        var across = side.Pages.Length;
        var left = ( Settings.SheetWidthMicrometers - across * pageWidthMicrometers ) / 2 + position * pageWidthMicrometers;

        // The fold is between the two pages of a side: the left page moves right, the right page left.
        var towardsFold = across == 2 ? position == 0 ? side.CreepMicrometers : - side.CreepMicrometers : 0;
        return new( left + towardsFold, ( Settings.SheetHeightMicrometers - pageHeightMicrometers ) / 2 );
    }

    private readonly record struct Sheet( ImmutableArray<int?> Front, ImmutableArray<int?>? Back, long Creep );

    /// <summary>Unfolded sheets: the pages in reading order, as many beside each other as the imposition states, on one side or on both.</summary>
    private static List<Sheet> Flat( int pageCount, int across, bool bothSides )
    {
        List<Sheet> sheets = [];
        for ( var first = 0; first < pageCount; first += bothSides ? 2 * across : across )
        {
            sheets.Add( new( Side( first ), bothSides ? Side( first + across ) : null, 0 ) );
        }

        return sheets;

        ImmutableArray<int?> Side( int first ) => [ .. Enumerable.Range( first, across ).Select( page => page < pageCount ? page : ( int? ) null ) ];
    }

    /// <summary>Folded sheets: one booklet of the whole book, or one booklet for every signature.</summary>
    private static List<Sheet> Folded( int pageCount, PrintImpositionSettings settings )
    {
        var signature = settings.Kind == PrintImpositionKind.Signatures ? settings.SignaturePages : Math.Max( pageCount, 1 );
        List<Sheet> sheets = [];
        for ( var first = 0; first < pageCount; first += signature )
        {
            var pages = Math.Min( signature, pageCount - first );
            var folded = ( pages + PagesPerFoldedSheet - 1 ) / PagesPerFoldedSheet;
            var padded = folded * PagesPerFoldedSheet;

            for ( var sheet = 0; sheet < folded; sheet ++ )
            {
                var creep = folded > 1 ? settings.CreepMicrometers * sheet / ( folded - 1 ) : 0;
                sheets.Add( new( [ Page( padded - 1 - 2 * sheet ), Page( 2 * sheet ) ],
                    [ Page( 2 * sheet + 1 ), Page( padded - 2 - 2 * sheet ) ],
                    creep ) );
            }

            continue;

            int? Page( int position ) => position < pages ? first + position : null;
        }

        return sheets;
    }
}
