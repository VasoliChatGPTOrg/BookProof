namespace Vipl.BookProof.Shell.Panels;

/// <summary>The parts of the status bar, in the order in which one row shows them.</summary>
internal sealed record StatusParts( Control Segments, Control Fields, Control Message, Control Document, Control Work, Control Processing, Control Position, Control Zoom )
{
    internal IEnumerable<Control> All => [ Segments, Fields, Message, Document, Work, Processing, Position, Zoom ];
}

/// <summary>
/// Shares the width of the status bar between its parts (#61, #573). The bar has one row, two rows or, on a small screen, a row for each kind of
/// information, and takes more rows while its parts do not fit. The zoom, the running work, the segments and the fields always have their width. Beside
/// them the note on processing gives way first, then the reading position; the location keeps a readable part and trims, too.
/// </summary>
internal sealed class StatusLayout : Panel
{
    /// <summary>The state and the message share the room that is left with the location at three to two.</summary>
    private const double StateShare = .6;

    private readonly StatusParts _parts;
    private readonly Dictionary<Control, double> _natural = [];

    internal StatusLayout( StatusParts parts )
    {
        _parts = parts;
        Children.AddRange( parts.All );
        foreach ( var part in Children )
        {
            part.ClipToBounds = true;
        }
    }

    /// <summary>One row of the bar: the state with the message, the location of the document and the parts at the end.</summary>
    private sealed record Row( Control[] State, Control[] Location, Control[] End )
    {
        internal IEnumerable<Control> Parts => [ .. State, .. Location, .. End ];

        internal int Groups => new[] { State, Location, End }.Count( group => group.Length > 0 );

        internal Row Visible() => new( Shown( State ), Shown( Location ), Shown( End ) );

        private static Control[] Shown( Control[] group ) => [ .. group.Where( part => part.IsVisible ) ];
    }

    /// <summary>The width of the window, which chooses the layout as long as its parts fit.</summary>
    internal double WindowWidth
    {
        get;
        set
        {
            field = value;
            InvalidateMeasure();
        }
    }

    /// <summary>Whether the message says why something failed. It then goes before the texts that trim, and gets a row of its own if that is not enough.</summary>
    internal bool MessageFirst
    {
        get;
        set
        {
            field = value;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride( Size availableSize )
    {
        foreach ( var part in Children )
        {
            part.Measure( Size.Infinity );
            _natural[ part ] = part.DesiredSize.Width;
        }

        double height = 0;
        foreach ( var row in Rows( availableSize.Width ) )
        {
            foreach ( var ( part, _, width ) in Share( row, availableSize.Width ) )
            {
                part.Measure( new( width, double.PositiveInfinity ) );
            }

            height += HeightOf( row );
        }

        return new( double.IsFinite( availableSize.Width ) ? availableSize.Width : _natural.Values.Sum(), height );
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        double top = 0;
        var rows = Rows( finalSize.Width );
        // A single row stands in the middle of a bar that is higher than its texts.
        var spare = rows.Length == 1 ? Math.Max( 0, finalSize.Height - HeightOf( rows[ 0 ] ) ) : 0;
        foreach ( var row in rows )
        {
            var height = HeightOf( row ) + spare;
            foreach ( var ( part, left, width ) in Share( row, finalSize.Width ) )
            {
                part.Arrange( new( left, top, width, height ) );
            }

            top += height;
        }

        return finalSize;
    }

    private static double HeightOf( Row row ) => row.Parts.Max( part => part.DesiredSize.Height );

    private Row[] Rows( double width )
    {
        var ( segments, fields, message, document, work, processing, position, zoom ) = _parts;
        Control[] state = [ segments, fields, message ];
        Row[] one = [ new( state, [ document ], [ work, processing, position, zoom ] ) ];
        Row[] two = [ new( state, [], [ processing, position, zoom ] ), new( [], [ document ], [ work ] ) ];
        Row[] together = [ new( state, [], [] ) ];
        // The segments and the reviewed count of a comparison are wider than a phone together.
        Row[] apart = [ new( [ segments ], [], [] ), new( [ fields, message ], [], [] ) ];
        Row[] stacked = [ .. Fits( together ) ? together : apart,
            new( [], [ document ], [] ),
            new( [], [], [ work ] ),
            new( [], [], [ processing, position ] ),
            new( [], [], [ zoom ] ) ];
        var rows = WindowWidth >= StudioLayout.Number( "Status.SingleRowWidth", this ) && Fits( one ) ? one :
            WindowWidth >= StudioLayout.Number( "Status.StackedBelow", this ) && Fits( two ) ? two : stacked;
        Row[] shown = [ .. rows.Select( row => row.Visible() ).Where( row => row.Groups > 0 ) ];
        if ( !MessageFirst || shown.Any( row => row.State.Contains( message ) && Spare( row, width ) >= _natural[ message ] ) )
            return shown;
        return [ new( [ message ], [], [] ),
            .. shown.Select( row => row with
        {
            State = [ .. row.State.Except( [ message ] ) ]
        } ).Where( row => row.Groups > 0 ) ];

        bool Fits( Row[] layout ) => layout.Select( row => row.Visible() ).All( row => Spare( row, width ) >= 0 );
    }

    /// <summary>What the parts that must stay readable leave of a row.</summary>
    private double Spare( Row row, double width ) => width - Gaps( row ) -
        row.Parts.Where( part => part != _parts.Message && part != _parts.Processing && part != _parts.Position ).Sum( part => part == _parts.Document ? LocationWidth : _natural[ part ] );

    private double LocationWidth => Math.Min( _natural[ _parts.Document ], StudioLayout.Number( "Status.DocumentMinWidth", this ) );

    private double PartGap => StudioLayout.Number( "Status.SegmentGap", this );

    private double GroupGap => StudioLayout.Number( "Status.MessageGap", this );

    private double Gaps( Row row ) => PartGap * ( Math.Max( 0, row.State.Length - 1 ) + Math.Max( 0, row.End.Length - 1 ) ) + GroupGap * ( row.Groups - 1 );

    /// <summary>The place and the width of each part of a row.</summary>
    private List<( Control Part, double Left, double Width )> Share( Row row, double width )
    {
        Dictionary<Control, double> widths = [];
        var spoken = MessageFirst && row.State.Contains( _parts.Message ) ? _natural[ _parts.Message ] : 0;
        var spare = Math.Max( 0, Spare( row, width ) - spoken );
        foreach ( var part in new[] { _parts.Position, _parts.Processing }.Where( row.End.Contains ) )
        {
            widths[ part ] = Math.Min( _natural[ part ], spare );
            spare -= widths[ part ];
        }

        foreach ( var part in row.State.Concat( row.End ).Where( part => part != _parts.Message && !widths.ContainsKey( part ) ) )
        {
            widths[ part ] = Math.Min( _natural[ part ], width );
        }

        var end = row.End.Sum( part => widths[ part ] ) + PartGap * Math.Max( 0, row.End.Length - 1 );
        var room = width - end - GroupGap * ( row.Groups - 1 );
        var stated = row.State.Where( widths.ContainsKey ).Sum( part => widths[ part ] ) + PartGap * Math.Max( 0, row.State.Length - 1 );
        var state = row.State.Length == 0 ? 0 : !row.State.Contains( _parts.Message ) ? Math.Min( stated, room ) : row.Location.Length == 0 ? room : Math.Min( Math.Max( room * StateShare, stated + spoken ), room - LocationWidth );
        widths[ _parts.Message ] = Math.Max( 0, state - stated );
        widths[ _parts.Document ] = Math.Max( 0, room - state );

        List<( Control, double, double )> places = [];
        double left = 0;
        foreach ( var group in new[] { row.State, row.Location, row.End }.Where( group => group.Length > 0 ) )
        {
            foreach ( var part in group )
            {
                places.Add( ( part, left, widths[ part ] ) );
                left += widths[ part ] + PartGap;
            }

            left += GroupGap - PartGap;
        }

        return places;
    }
}
