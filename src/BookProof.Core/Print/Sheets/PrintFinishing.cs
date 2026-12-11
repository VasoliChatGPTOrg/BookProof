namespace Vipl.BookProof.Core;

/// <summary>
/// The printer of the finishing simulation (#597): how far it puts the back of a sheet from where it was asked to, in
/// micrometres, right and down as the back is printed. No real printer was available to verify imposition; this stands in
/// for one, and <see cref="PrintFinishing"/> documents what it assumes.
/// </summary>
public readonly record struct PrintSimulatedPrinter( long BackShiftX, long BackShiftY );

/// <summary>A page of the finished book as a reader meets it: its zero-based position in the print (null for a blank) and whether it reads upright.</summary>
public readonly record struct PrintFinishedPage( int? Page, bool Upright );

/// <summary>
/// What the finishing simulation reads from the printed sheets: the pages in the order a reader meets them, the largest
/// distance between a page and the page printed behind it, and whether the sheets were fed back in the order the backs were
/// printed.
/// </summary>
public sealed record PrintFinishedBook( ImmutableArray<PrintFinishedPage> Pages, long MisregistrationMicrometers, bool FedInOrder )
{
    /// <summary>The printed pages in the order a reader meets them, without the blanks.</summary>
    public ImmutableArray<int> Order => [ .. Pages.Select( page => page.Page ).OfType<int>() ];

    /// <summary>Whether every printed page reads upright.</summary>
    public bool Upright => Pages.All( page => page.Page is null || page.Upright );
}

/// <summary>
/// Prints the sides of a plan on simulated sheets and finishes them as a person would, then reads the book (#597, standing
/// in for the real printer that #462 and #597 ask for). It works from the geometry alone, not from the plan's own order of
/// pages, so it checks the plan independently:
/// <list type="bullet">
/// <item>Each side is drawn where <see cref="PrintImpositionPlan.AsPrinted"/> puts it; the simulated printer then moves
/// each back by its own shift.</item>
/// <item>A duplex printer turns the sheet over its upper edge for a long-edge turn of a landscape sheet and a short-edge
/// turn of a portrait one, and over its side edge otherwise. For manual duplex the person turns the printed stack over its
/// side edge and feeds it again in the order it came out, so the backs must be printed in the order of the fronts.</item>
/// <item>A reader turns a sheet over its side edge. A page reads upright where it was printed upright on the front, or on
/// the back exactly when the back was turned by half a turn for a sheet the printer turned over its upper edge.</item>
/// <item>Folded sheets are folded in the middle with the front outside, nested within their signature, and the signatures
/// gathered in order; the leaf away from the binding edge comes first. Unfolded sheets are read side by side, front then
/// back, each side row by row from the binding edge.</item>
/// </list>
/// What the simulation cannot show is the paper path of a particular printer: whether it really turns the sheet as
/// assumed above, and its own shift, which a test print measures and the printer offsets of the profile make up for.
/// </summary>
public static class PrintFinishing
{
    private readonly record struct Cell( int? Page, PrintBox Box, bool Upright );

    /// <param name="plan">The plan of the sheets.</param>
    /// <param name="pageWidthMicrometers">The width of a page.</param>
    /// <param name="pageHeightMicrometers">The height of a page.</param>
    /// <param name="printer">The simulated printer.</param>
    public static PrintFinishedBook Simulate( PrintImpositionPlan plan, long pageWidthMicrometers, long pageHeightMicrometers, PrintSimulatedPrinter printer = default )
    {
        ArgumentNullException.ThrowIfNull( plan );
        var settings = plan.Settings;
        var ( width, height ) = ( settings.SheetWidthMicrometers, settings.SheetHeightMicrometers );
        var overUpperEdge = settings.Duplex switch
        {
            PrintSheetDuplex.LongEdge => width > height,
            PrintSheetDuplex.ShortEdge => width <= height,
            _ => false
        };

        // Every page as it lies on the sheet, seen from the front, and whether a reader sees it upright.
        var fronts = new List<Cell>[ plan.SheetCount ];
        var backs = new List<Cell>?[ plan.SheetCount ];
        foreach ( var side in plan.Sides )
        {
            var cells = side.Pages.Select( ( page, position ) => new Cell( page, FromFront( Printed( side, position ), side.Back ), side.Back ? side.Rotated == overUpperEdge : !side.Rotated ) );
            var sideCells = side.Back ? backs[ side.Sheet ] ??= [] : fronts[ side.Sheet ] ??= [];
            sideCells.AddRange( cells );
        }

        var misregistration = Enumerable.Range( 0, plan.SheetCount )
            .SelectMany( sheet => backs[ sheet ] is { } back
                ? fronts[ sheet ].Select( front => Distance( front.Box, Behind( front.Box, back ).Box ) )
                : [] )
            .DefaultIfEmpty( 0 )
            .Max();
        var pages = settings.Folds ? Folded( fronts, backs, plan, settings.BoundRight ) : Unfolded( fronts, backs, width, settings.BoundRight );
        return new( [ .. pages ], misregistration, FedInOrder( plan ) );

        PrintBox Printed( PrintSheetSide side, int position )
        {
            var printed = plan.AsPrinted( side, plan.Trim( side, position, pageWidthMicrometers, pageHeightMicrometers ) );
            return side.Back ? printed.Moved( printer.BackShiftX, printer.BackShiftY ) : printed;
        }

        // A box on the back, as it lies seen from the front: mirrored across the edge the sheet was turned over.
        PrintBox FromFront( PrintBox box, bool back ) => !back ? box
            : overUpperEdge ? box with
            {
                Top = height - box.Top - box.Height
            }
            : box with
            {
                Left = width - box.Left - box.Width
            };
    }

    /// <summary>The page on the back that lies behind a box of the front: the one whose centre is nearest.</summary>
    private static Cell Behind( PrintBox front, List<Cell> back ) => back.MinBy( cell => Distance( Centre( cell.Box ), Centre( front ) ) );

    private static PrintBox Centre( PrintBox box ) => new( box.Left + box.Width / 2, box.Top + box.Height / 2, 0, 0 );

    private static long Distance( PrintBox one, PrintBox other ) => Math.Max( Math.Abs( one.Left - other.Left ), Math.Abs( one.Top - other.Top ) );

    /// <summary>Folded sheets, nested within their signature: the outer halves first, then back out through the inner halves.</summary>
    private static IEnumerable<PrintFinishedPage> Folded( List<Cell>[] fronts, List<Cell>?[] backs, PrintImpositionPlan plan, bool boundRight )
    {
        var signatures = plan.Sides
            .Select( side => ( side.Signature, side.Sheet ) )
            .Distinct()
            .GroupBy( sheet => sheet.Signature )
            .OrderBy( signature => signature.Key );
        foreach ( var signature in signatures )
        {
            var sheets = signature.Select( sheet => sheet.Sheet ).Order().ToArray();

            // The leaf away from the binding edge: its outside, then its inside, sheet by sheet inwards.
            foreach ( var sheet in sheets )
            {
                yield return Read( Half( fronts[ sheet ], !boundRight ) );
                yield return Read( Half( backs[ sheet ] ?? [], !boundRight ) );
            }

            // The leaf at the binding edge: its inside, then its outside, sheet by sheet outwards.
            foreach ( var sheet in sheets.Reverse() )
            {
                yield return Read( Half( backs[ sheet ] ?? [], boundRight ) );
                yield return Read( Half( fronts[ sheet ], boundRight ) );
            }
        }
    }

    /// <summary>The page of a folded side that lies on its right or on its left half, seen from the front.</summary>
    private static Cell? Half( List<Cell> cells, bool right ) => cells.Count == 0 ? null : right ? cells.MaxBy( cell => cell.Box.Left ) : cells.MinBy( cell => cell.Box.Left );

    /// <summary>Unfolded sheets, side by side: the front, then the back as a reader sees it after turning the sheet over its side edge.</summary>
    private static IEnumerable<PrintFinishedPage> Unfolded( List<Cell>[] fronts, List<Cell>?[] backs, long width, bool boundRight )
    {
        for ( var sheet = 0; sheet < fronts.Length; sheet ++ )
        {
            foreach ( var cell in Rows( fronts[ sheet ], cell => cell.Box.Left, boundRight ) )
            {
                yield return Read( cell );
            }

            foreach ( var cell in Rows( backs[ sheet ] ?? [], cell => width - cell.Box.Left - cell.Box.Width, boundRight ) )
            {
                yield return Read( cell );
            }
        }
    }

    /// <summary>The pages of a side row by row, each row from the binding edge, by where a reader sees their left edge.</summary>
    private static IEnumerable<Cell> Rows( List<Cell> cells, Func<Cell, long> seenLeft, bool boundRight ) => cells
        .OrderBy( cell => cell.Box.Top )
        .ThenBy( cell => boundRight ? - seenLeft( cell ) : seenLeft( cell ) );

    private static PrintFinishedPage Read( Cell? cell ) => cell is { } read ? new( read.Page, read.Upright ) : new( null, true );

    /// <summary>
    /// Whether every back is printed on its own sheet: right after its front on a duplex printer, or, for manual duplex, in
    /// the order the fronts were printed, since the person feeds the printed stack again as it came out.
    /// </summary>
    private static bool FedInOrder( PrintImpositionPlan plan )
    {
        if ( plan.Settings.Duplex == PrintSheetDuplex.Manual )
            return plan.Sides.Where( side => !side.Back ).Select( side => side.Sheet ).SequenceEqual( plan.Sides.Where( side => side.Back ).Select( side => side.Sheet ) );

        return plan.Sides.Select( ( side, index ) => !side.Back || ( index > 0 && plan.Sides[ index - 1 ] is { Back: false } front && front.Sheet == side.Sheet ) ).All( fed => fed );
    }
}
