namespace Vipl.BookProof.PrintModel;

/// <summary>Why a plan cannot be printed as the profile states it.</summary>
public enum PrintImpositionProblem
{
    /// <summary>
    /// The pages beside each other, at their own size with bleed, are larger than the printable area of the sheet, or the
    /// sheet leaves pages that are to fit it no room at all (#419). Nothing is scaled unless the profile asks for it.
    /// </summary>
    PagesDoNotFitSheet,

    /// <summary>Folded sheets need both of their sides, but the profile prints one side only.</summary>
    FoldedSheetsNeedBothSides,

    /// <summary>A signature of a stated count of pages that whole folded sheets of four pages cannot make (#597).</summary>
    SignatureIsNotWholeSheets,

    /// <summary>The pages fit the printable area, but the printer offsets move them and their bleed into the hard margin (#597).</summary>
    OffsetsLeavePrintableArea
}

/// <summary>
/// One side of a sheet: the sheet it belongs to, whether it is the back, the pages on it row by row from the left by
/// their zero-based position in the book (null for a blank), whether the side is turned by half a turn so that it reads
/// upright once the sheet is turned over, how far its pages move towards the fold, and the zero-based booklet or
/// signature its folded sheet is nested in (#597; zero for unfolded sheets).
/// </summary>
public sealed record PrintSheetSide( int Sheet, bool Back, ImmutableArray<int?> Pages, bool Rotated, long CreepMicrometers, int Signature = 0 );

/// <summary>
/// What the pages beside each other need of a sheet and what its printable area offers (#591), in micrometres: the pages
/// across at their own size with the bleed around the block, against the sheet less its hard margins. A sheet that does
/// not fit them is a problem, unless the profile asks for pages that fit the sheet (#419). Issue #597: the rows of a grid
/// count as the pages across do, and pages that are cut apart keep the bleed of both between them.
/// </summary>
public readonly record struct PrintSheetFit( int PagesAcross, long NeededWidth, long NeededHeight, long PrintableWidth, long PrintableHeight, int PagesDown = 1 )
{
    public bool Fits => NeededWidth <= PrintableWidth && NeededHeight <= PrintableHeight;

    /// <param name="settings">The sheet and binding settings.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    public static PrintSheetFit Of( PrintImpositionSettings settings, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( settings );
        return new( settings.PagesAcross,
            PrintImpositionPlan.BlockLength( settings.PagesAcross, pageWidthMicrometers, settings.GutterMicrometers ) + 2 * settings.BleedMicrometers,
            PrintImpositionPlan.BlockLength( settings.PagesDown, pageHeightMicrometers, settings.GutterMicrometers ) + 2 * settings.BleedMicrometers,
            settings.SheetWidthMicrometers - 2 * settings.HardMarginMicrometers,
            settings.SheetHeightMicrometers - 2 * settings.HardMarginMicrometers,
            settings.PagesDown );
    }

    /// <summary>Whether the pages still fit once the printer offsets move them as far as they move either side.</summary>
    public bool FitsWith( PrintSheetOffsets offsets ) =>
        NeededWidth + 2 * offsets.Largest.X <= PrintableWidth && NeededHeight + 2 * offsets.Largest.Y <= PrintableHeight;

    /// <summary>
    /// The largest even scale at which the pages and their bleed stay inside the printable area (#419: "sheet fit/printable
    /// bounds"), wherever the printer offsets move them and with room for the marks the profile asks for, which keep their
    /// own length. Null where the sheet leaves no room; without a page there is nothing to scale.
    /// </summary>
    public PrintSheetScale? ScaleToFit( PrintImpositionSettings settings )
    {
        ArgumentNullException.ThrowIfNull( settings );
        if ( NeededWidth <= 0 || NeededHeight <= 0 )
            return PrintSheetScale.ActualSize;

        var marks = settings.CropMarks ? PrintImpositionSettings.MarkGapMicrometers + PrintImpositionSettings.MarkLengthMicrometers : 0;
        var ( offsetX, offsetY ) = settings.Offsets.Largest;
        var ( width, height ) = ( PrintableWidth - 2 * ( offsetX + marks ), PrintableHeight - 2 * ( offsetY + marks ) );
        if ( width <= 0 || height <= 0 )
            return null;

        // The smaller of the two ratios, compared by their cross products so that neither is rounded.
        return width * NeededHeight < height * NeededWidth ? new( width, NeededWidth ) : new( height, NeededHeight );
    }
}

/// <summary>
/// The scale of the pages on a sheet (#419) as the ratio of the length they are given to the length they need, both in
/// micrometres: a scaled length is then rounded once, and the pages fill exactly the area they were fitted to.
/// </summary>
public readonly record struct PrintSheetScale( long Given, long Needed )
{
    public static PrintSheetScale ActualSize { get; } = new( 1, 1 );

    public bool IsActualSize => Given == Needed;

    public decimal Factor => Given / ( decimal ) Needed;

    /// <summary>A length at this scale, rounded down so that pages never grow past the area they were fitted to.</summary>
    public long Of( long length ) => length * Given / Needed;
}

/// <summary>
/// The pages of one side of a sheet as one block, centred on the sheet at the scale of its plan, in micrometres before the
/// side is turned: the top-left corner of the block, the size of a page, the gutter between two pages and the bleed.
/// </summary>
public readonly record struct PrintSheetBlock( long Left, long Top, long PageWidth, long PageHeight, long Gutter, long Bleed, int PagesAcross, int PagesDown )
{
    public long Width => PrintImpositionPlan.BlockLength( PagesAcross, PageWidth, Gutter );

    public long Height => PrintImpositionPlan.BlockLength( PagesDown, PageHeight, Gutter );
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
/// <item>Pages keep their size and a sheet too small for them is a problem, unless the profile asks for pages that fit the
/// sheet: then they and their bleed are scaled evenly by <see cref="Scale"/>, while the creep, the printer offsets and the
/// marks stay the lengths of paper they are (#419). They are centred on the sheet as one block.</item>
/// </list>
/// Issue #597 adds: a grid of pages filled row by row; signatures of any whole count of folded sheets; a book bound on
/// its right edge, whose sides are the mirror image of a book bound on the left (every row read from the right); pages
/// that are cut apart, which stand the bleed of both apart and keep their bleed, while folded pages meet at the fold and
/// keep their bleed on the other three edges; and printer offsets, which move each side as it is printed.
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
        var sheets = settings.Folds ? Folded( pageCount, settings ) : Flat( pageCount, settings.PagesPerSide, bothSides );
        var sides = sheets.SelectMany( ( sheet, index ) => new[]
        {
            new PrintSheetSide( index, false, Bound( sheet.Front ), false, sheet.Creep, sheet.Signature ),
            sheet.Back is { } back ? new PrintSheetSide( index, true, Bound( back ), rotatesBack, sheet.Creep, sheet.Signature ) : null
        } ).OfType<PrintSheetSide>();
        if ( settings.Duplex == PrintSheetDuplex.Manual )
        {
            sides = sides.OrderBy( side => side.Back ).ThenBy( side => side.Sheet );
        }

        var fit = PrintSheetFit.Of( settings, pageWidthMicrometers, pageHeightMicrometers );
        var scale = settings.Scaling == PrintSheetScaling.Fit ? fit.ScaleToFit( settings ) : PrintSheetScale.ActualSize;
        return new( settings, [ .. sides ], sheets.Count, Check( settings, fit, scale is not null ) )
        {
            Scale = scale ?? PrintSheetScale.ActualSize
        };

        // A book bound on its right edge reads every row from the right: its sides are the mirror image of the left-bound ones.
        ImmutableArray<int?> Bound( ImmutableArray<int?> pages ) => settings.BoundRight
            ? [ .. pages.Chunk( settings.PagesAcross ).SelectMany( row => row.Reverse() ) ]
            : pages;
    }

    /// <summary>The scale the pages are printed at: their own size unless the profile asks for pages that fit the sheet (#419).</summary>
    public PrintSheetScale Scale { get; private init; } = PrintSheetScale.ActualSize;

    /// <summary>
    /// The intentional blanks on the sheets (#419: "blank padding"; "validate even/odd page counts"): the positions that
    /// carry no page of the book because the sheets hold more positions than the book has pages.
    /// </summary>
    public int BlankPages => Sides.Sum( side => side.Pages.Count( page => page is null ) );

    /// <summary>
    /// The pages of the book in the last signature when it holds fewer than the stated count (#419: "signature
    /// remainders"), or null when every signature is full or the plan has no signatures.
    /// </summary>
    public int? SignatureRemainder( int pageCount ) =>
        Settings is { Kind: PrintImpositionKind.Signatures, SignaturePages: > 0 } && pageCount % Settings.SignaturePages is var remainder and > 0 ? remainder : null;

    /// <summary>The length of pages in a row or a column with the gutter between them.</summary>
    public static long BlockLength( int pages, long pageLength, long gutter ) => pages * pageLength + Math.Max( pages - 1, 0 ) * gutter;

    /// <summary>The pages of a side as one block, at the scale of the plan, before any of them moves towards the fold.</summary>
    /// <param name="pageWidthMicrometers">The width of a page of the book.</param>
    /// <param name="pageHeightMicrometers">The height of a page of the book.</param>
    public PrintSheetBlock Block( long pageWidthMicrometers, long pageHeightMicrometers )
    {
        var ( width, height, bleed ) = ( Scale.Of( pageWidthMicrometers ), Scale.Of( pageHeightMicrometers ), Scale.Of( Settings.BleedMicrometers ) );
        var gutter = Settings.Folds ? 0 : 2 * bleed;
        return new( ( Settings.SheetWidthMicrometers - BlockLength( Settings.PagesAcross, width, gutter ) ) / 2,
            ( Settings.SheetHeightMicrometers - BlockLength( Settings.PagesDown, height, gutter ) ) / 2,
            width,
            height,
            gutter,
            bleed,
            Settings.PagesAcross,
            Settings.PagesDown );
    }

    /// <summary>Where the page in a position of a side stands on the sheet, at the scale of the plan, moved towards the fold by the creep of the side.</summary>
    /// <param name="side">The side of the sheet.</param>
    /// <param name="position">The position of the page on the side, row by row from the left.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    public PrintPagePlace Place( PrintSheetSide side, int position, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( side );
        var ( column, row ) = ( position % Settings.PagesAcross, position / Settings.PagesAcross );
        var block = Block( pageWidthMicrometers, pageHeightMicrometers );
        var left = block.Left + column * ( block.PageWidth + block.Gutter );
        var top = block.Top + row * ( block.PageHeight + block.Gutter );

        // The fold is between the two pages of a folded side: the left page moves right, the right page left.
        var towardsFold = Settings.Folds ? column == 0 ? side.CreepMicrometers : - side.CreepMicrometers : 0;
        return new( left + towardsFold, top );
    }

    /// <summary>The trim of the page in a position of a side on the sheet, before the side is turned.</summary>
    public PrintBox Trim( PrintSheetSide side, int position, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        var place = Place( side, position, pageWidthMicrometers, pageHeightMicrometers );
        var block = Block( pageWidthMicrometers, pageHeightMicrometers );
        return new( place.LeftMicrometers, place.TopMicrometers, block.PageWidth, block.PageHeight );
    }

    /// <summary>
    /// The trim of the page in a position of a side with its bleed, before the side is turned (#597): the page as far as it
    /// is drawn. A page of a folded sheet has no bleed at the fold, where it meets the page beside it.
    /// </summary>
    public PrintBox Bleed( PrintSheetSide side, int position, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        var bleed = Block( pageWidthMicrometers, pageHeightMicrometers ).Bleed;
        var column = position % Settings.PagesAcross;
        var ( left, right ) = Settings.Folds ? column == 0 ? ( bleed, 0L ) : ( 0L, bleed ) : ( bleed, bleed );
        return Trim( side, position, pageWidthMicrometers, pageHeightMicrometers ).Inset( - left, - bleed, - right, - bleed );
    }

    /// <summary>A box of a side as the printer puts it on the sheet: turned with the side where the plan turns it, then moved by the printer offset of the side (#597).</summary>
    public PrintBox AsPrinted( PrintSheetSide side, PrintBox box )
    {
        ArgumentNullException.ThrowIfNull( side );
        var turned = side.Rotated ? box.Turned( Settings.SheetWidthMicrometers, Settings.SheetHeightMicrometers ) : box;
        var ( x, y ) = Settings.Offsets.Of( side.Back );
        return turned.Moved( x, y );
    }

    private static ImmutableArray<PrintImpositionProblem> Check( PrintImpositionSettings settings, PrintSheetFit fit, bool hasRoom )
    {
        var problems = ImmutableArray.CreateBuilder<PrintImpositionProblem>();
        var fitted = settings.Scaling == PrintSheetScaling.Fit;
        if ( fitted ? !hasRoom : !fit.Fits )
        {
            problems.Add( PrintImpositionProblem.PagesDoNotFitSheet );
        }
        else if ( !fitted && !fit.FitsWith( settings.Offsets ) )
        {
            problems.Add( PrintImpositionProblem.OffsetsLeavePrintableArea );
        }

        if ( settings is { Folds: true, Duplex: PrintSheetDuplex.Off } )
        {
            problems.Add( PrintImpositionProblem.FoldedSheetsNeedBothSides );
        }

        if ( settings.Kind == PrintImpositionKind.Signatures && ( settings.SignaturePages < PagesPerFoldedSheet || settings.SignaturePages % PagesPerFoldedSheet != 0 ) )
        {
            problems.Add( PrintImpositionProblem.SignatureIsNotWholeSheets );
        }

        return problems.ToImmutable();
    }

    private readonly record struct Sheet( ImmutableArray<int?> Front, ImmutableArray<int?>? Back, long Creep, int Signature );

    /// <summary>Unfolded sheets: the pages in reading order, as many on each side as the imposition states, on one side or on both.</summary>
    private static List<Sheet> Flat( int pageCount, int perSide, bool bothSides )
    {
        List<Sheet> sheets = [];
        for ( var first = 0; first < pageCount; first += bothSides ? 2 * perSide : perSide )
        {
            sheets.Add( new( Side( first ), bothSides ? Side( first + perSide ) : null, 0, 0 ) );
        }

        return sheets;

        ImmutableArray<int?> Side( int first ) => [ .. Enumerable.Range( first, perSide ).Select( page => page < pageCount ? page : ( int? ) null ) ];
    }

    /// <summary>
    /// Folded sheets: one booklet of the whole book, or one booklet for every signature. A signature that whole sheets
    /// cannot make is a problem of the plan; its sheets are still worked out from the next whole count, so that the
    /// sheet view can show what the stated count would need.
    /// </summary>
    private static List<Sheet> Folded( int pageCount, PrintImpositionSettings settings )
    {
        var signature = settings.Kind == PrintImpositionKind.Signatures
            ? Math.Max( ( settings.SignaturePages + PagesPerFoldedSheet - 1 ) / PagesPerFoldedSheet, 1 ) * PagesPerFoldedSheet
            : Math.Max( pageCount, 1 );
        List<Sheet> sheets = [];
        for ( var first = 0; first < pageCount; first += signature )
        {
            var pages = Math.Min( signature, pageCount - first );
            var folded = ( pages + PagesPerFoldedSheet - 1 ) / PagesPerFoldedSheet;
            var padded = folded * PagesPerFoldedSheet;
            var gathering = first / signature;

            for ( var sheet = 0; sheet < folded; sheet ++ )
            {
                var creep = folded > 1 ? settings.CreepMicrometers * sheet / ( folded - 1 ) : 0;
                sheets.Add( new( [ Page( padded - 1 - 2 * sheet ), Page( 2 * sheet ) ],
                    [ Page( 2 * sheet + 1 ), Page( padded - 2 - 2 * sheet ) ],
                    creep,
                    gathering ) );
            }

            continue;

            int? Page( int position ) => position < pages ? first + position : null;
        }

        return sheets;
    }
}
