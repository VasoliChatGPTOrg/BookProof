namespace Vipl.BookProof.PrintModel;

/// <summary>The units the preview shows beside each other, from left to right; null is a place nothing stands on.</summary>
public sealed record PrintPreviewSpread( ImmutableArray<int?> Units )
{
    /// <summary>The first unit of the spread in the order of the book or of printing.</summary>
    public int First => Units.OfType<int>().Min();

    public bool Holds( int unit ) => Units.Contains( unit );
}

/// <summary>
/// The units of a print preview and the way through them (#446), worked out from the count of pages of the layout and
/// the plan of its sheets: the same two things the output is written from, so the preview can show no page or side the
/// output does not have.
/// <list type="bullet">
/// <item>Facing pages are the spreads of the bound book: the first page stands alone on the side away from the binding,
/// then the pages face each other two by two.</item>
/// <item>Facing sides are the front and the back of one sheet.</item>
/// <item>The view stands on a page and on a side at once. Moving through pages takes the side that carries the page;
/// moving through sides takes the first page of the side, where it has one. Changing surface or arrangement moves
/// nowhere.</item>
/// </list>
/// </summary>
public sealed class PrintPreviewPlan
{
    /// <summary>The units a <see cref="PrintPreviewArrangement.Multiple"/> arrangement shows at once, as a grid of <see cref="MultipleColumns"/> columns.</summary>
    public const int MultipleUnits = 8, MultipleColumns = 4;

    private readonly Lazy<ImmutableArray<PrintPreviewSpread>> _pages, _sides, _facingPages, _facingSides, _manyPages, _manySides;

    private PrintPreviewPlan( int pageCount, PrintImpositionPlan sheets )
    {
        PageCount = pageCount;
        Sheets = sheets;
        _pages = new( () => Groups( PageCount, 1 ) );
        _sides = new( () => Groups( Sheets.Sides.Length, 1 ) );
        _manyPages = new( () => Groups( PageCount, MultipleUnits ) );
        _manySides = new( () => Groups( Sheets.Sides.Length, MultipleUnits ) );
        _facingPages = new( FacingPages );
        _facingSides = new( FacingSides );
    }

    public int PageCount { get; }

    public PrintImpositionPlan Sheets { get; }

    /// <param name="pageCount">The count of pages of the layout.</param>
    /// <param name="sheets">The plan of the sheets of the same layout, whose binding edge the spreads have too (#618).</param>
    public static PrintPreviewPlan Create( int pageCount, PrintImpositionPlan sheets )
    {
        ArgumentOutOfRangeException.ThrowIfNegative( pageCount );
        ArgumentNullException.ThrowIfNull( sheets );
        return new( pageCount, sheets );
    }

    public int UnitCount( PrintPreviewSurface surface ) => surface == PrintPreviewSurface.Sheets ? Sheets.Sides.Length : PageCount;

    /// <summary>Every group of units the arrangement shows together, in order.</summary>
    public ImmutableArray<PrintPreviewSpread> Spreads( PrintPreviewArrangement arrangement, PrintPreviewSurface surface )
    {
        var sheets = surface == PrintPreviewSurface.Sheets;
        return arrangement switch
        {
            PrintPreviewArrangement.Facing => ( sheets ? _facingSides : _facingPages ).Value,
            PrintPreviewArrangement.Multiple => ( sheets ? _manySides : _manyPages ).Value,
            _ => ( sheets ? _sides : _pages ).Value
        };
    }

    /// <summary>The units in order, as many to a group as stated.</summary>
    private static ImmutableArray<PrintPreviewSpread> Groups( int count, int size ) =>
        [ .. Enumerable.Range( 0, count ).Chunk( size ).Select( units => new PrintPreviewSpread( [ .. units.Select( unit => ( int? ) unit ) ] ) ) ];

    /// <summary>The view standing inside the layout and its sheets: a place beyond the last unit becomes the last unit.</summary>
    public PrintPreviewView Normalize( PrintPreviewView view )
    {
        ArgumentNullException.ThrowIfNull( view );
        return view with
        {
            Page = Math.Clamp( view.Page, 0, Math.Max( PageCount - 1, 0 ) ),
            Side = Math.Clamp( view.Side, 0, Math.Max( Sheets.Sides.Length - 1, 0 ) ),
            ZoomPercent = PrintPreviewScale.Clamp( view.ZoomPercent )
        };
    }

    /// <summary>The view standing on a unit of its own surface, and on what belongs to it in the other surface.</summary>
    public PrintPreviewView Go( PrintPreviewView view, int unit )
    {
        view = Normalize( view );
        var count = UnitCount( view.Surface );
        if ( count == 0 )
            return view;

        unit = Math.Clamp( unit, 0, count - 1 );
        if ( view.Surface == PrintPreviewSurface.Sheets )
        {
            return view with
            {
                Side = unit,
                Page = Sheets.Sides[ unit ].Pages.OfType<int>().DefaultIfEmpty( view.Page ).Min()
            };
        }

        var side = SideOf( unit );
        return view with
        {
            Page = unit,
            Side = side < 0 ? view.Side : side
        };
    }

    /// <summary>The view standing on a page of the book on either surface: on the page itself, or on the side that carries it.</summary>
    public PrintPreviewView GoToPage( PrintPreviewView view, int page )
    {
        ArgumentNullException.ThrowIfNull( view );
        page = Math.Clamp( page, 0, Math.Max( PageCount - 1, 0 ) );
        return Normalize( view with
        {
            Page = page,
            Side = SideOf( page )
        } );
    }

    /// <summary>The side that carries a page, in printing order, or -1 where the sheets cannot be printed and carry none.</summary>
    public int SideOf( int page )
    {
        for ( var side = 0; side < Sheets.Sides.Length; side ++ )
        {
            if ( Sheets.Sides[ side ].Pages.Contains( page ) )
                return side;
        }

        return - 1;
    }

    /// <summary>The position, among <see cref="Spreads"/>, of the group the view stands in; -1 where there is nothing to show.</summary>
    public int SpreadIndex( PrintPreviewView view )
    {
        view = Normalize( view );
        var spreads = Spreads( view.Arrangement, view.Surface );
        for ( var index = 0; index < spreads.Length; index ++ )
        {
            if ( spreads[ index ].Holds( view.Unit ) )
                return index;
        }

        return - 1;
    }

    public bool CanStep( PrintPreviewView view, bool forward )
    {
        var index = SpreadIndex( view );
        return index >= 0 && ( forward ? index < Spreads( view.Arrangement, view.Surface ).Length - 1 : index > 0 );
    }

    /// <summary>The view on the next, or the previous, group of its arrangement; the same view at either end.</summary>
    public PrintPreviewView Step( PrintPreviewView view, bool forward )
    {
        if ( !CanStep( view, forward ) )
            return Normalize( view );
        var spreads = Spreads( view.Arrangement, view.Surface );
        return Go( view, spreads[ SpreadIndex( view ) + ( forward ? 1 : - 1 ) ].First );
    }

    private ImmutableArray<PrintPreviewSpread> FacingPages()
    {
        var spreads = ImmutableArray.CreateBuilder<PrintPreviewSpread>();

        // The first page is a right-hand page of a book bound on the left, and a left-hand page of one bound on the right.
        for ( var outer = - 1; outer < PageCount && PageCount > 0; outer += 2 )
        {
            int? before = outer >= 0 ? outer : null;
            int? after = outer + 1 < PageCount ? outer + 1 : null;
            spreads.Add( new( Sheets.Settings.BoundRight ? [ after, before ] : [ before, after ] ) );
        }

        return spreads.ToImmutable();
    }

    private ImmutableArray<PrintPreviewSpread> FacingSides() =>
    [
        .. Sheets.Sides
            .Select( ( side, index ) => ( side.Sheet, side.Back, Index: index ) )
            .GroupBy( side => side.Sheet )
            .OrderBy( sheet => sheet.Key )
            .Select( sheet => new PrintPreviewSpread( [ .. sheet.OrderBy( side => side.Back ).Select( side => ( int? ) side.Index ) ] ) )
    ];
}
