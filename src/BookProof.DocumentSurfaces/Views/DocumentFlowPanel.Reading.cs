using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The reader's place in the flow (#434): what the viewport shows, how a new layout brings it back, and how the reader turns from screen to screen.</summary>
public sealed partial class DocumentFlowPanel
{
    /// <summary>
    /// A place in the flow: the item that holds it and the share of that item above it. The place stands <paramref name="Below"/> the top of the viewport; null
    /// shows it with the whole band of reading columns that holds it, or in one column at the top.
    /// </summary>
    private readonly record struct ReadingPlace( int Item, double Share, double? Below );

    private ScrollViewer? _readingViewport;

    /// <summary>The column count and width of the last column layout; a different one moves the reading text.</summary>
    private ( int Count, double Width )? _columnLayout;

    /// <summary>The tops of the bands of reading columns; none in one column and on sheets.</summary>
    private IReadOnlyList<double> _bands = [];

    /// <summary>Whether the page stands in a comparison, which aligns the text of its books, whatever stands above it on either side.</summary>
    public bool Compared { get; init; }

    /// <summary>Whether a place is shown by its text alone: in a comparison, and in bands of reading columns, which are always shown whole.</summary>
    public bool TextLeads => Compared || _bands.Count > 0;

    /// <summary>The place that waits for the end of a layout which moved it.</summary>
    private ReadingPlace? _pendingPlace;

    /// <summary>The place that was brought back into the columns. Two columns can begin at the same height, so it stays the reader's until the next scroll.</summary>
    private ReadingPlace? _restoredPlace;

    protected override void OnAttachedToVisualTree( VisualTreeAttachmentEventArgs e )
    {
        base.OnAttachedToVisualTree( e );
        _readingViewport = this.FindAncestorOfType<ScrollViewer>();
        _readingViewport?.PropertyChanged += OnReadingViewportChanged;
    }

    protected override void OnDetachedFromVisualTree( VisualTreeAttachmentEventArgs e )
    {
        _readingViewport?.PropertyChanged -= OnReadingViewportChanged;
        _readingViewport = null;
        _restoredPlace = null;
        base.OnDetachedFromVisualTree( e );
    }

    /// <summary>Column bands follow the viewport's height, so a taller or shorter window lays the columns out again.</summary>
    private void OnReadingViewportChanged( object? sender, AvaloniaPropertyChangedEventArgs change )
    {
        if ( change.Property == ScrollViewer.OffsetProperty && !LayoutValue.Unchanged( change.GetOldValue<Vector>().Y, change.GetNewValue<Vector>().Y ) )
        {
            _restoredPlace = null;
        }
        if ( change.Property == ScrollViewer.ViewportProperty && change.GetOldValue<Size>().Height is var old && !LayoutValue.Unchanged( old, change.GetNewValue<Size>().Height )
            && Flow == DocumentFlow.Continuous && Presentation.Columns != 1 )
        {
            InvalidateMeasure();
        }
    }

    /// <summary>
    /// Reads the first block that the viewport shows. In reading columns the first flow item in reading order holds it: a later column can start higher than
    /// the first one.
    /// </summary>
    public ReadingPosition? ReadPosition( double offset, IEnumerable<( ( string Path, int Index ) Key, Control Value )> blocks )
    {
        var place = _bands.Count > 0 ? ViewedPlace() : null;
        var ( holder, top ) = place is { } viewed ? ( Children[ viewed.Item + DecoratorCount ], TopOf( viewed ) ) : ( this, offset );
        var held = blocks
            .Where( entry => entry.Value.GetSelfAndVisualAncestors().Contains( holder ) )
            .Select( entry => ( entry.Key, Control: entry.Value, Top: TopOf( entry.Value ) ) )
            .ToArray();
        var target = held
            .Where( entry => entry.Top + entry.Control.Bounds.Height >= top )
            .OrderBy( entry => entry.Top ).FirstOrDefault();
        if ( target.Control is null )
            return null;
        var location = ( DocumentLocation ) target.Control.Tag!;
        return new( location with
        {
            BlockIndex = target.Key.Index,
            SourceOffset = null
        },
            Math.Clamp( ( top - target.Top ) / Math.Max( 1, target.Control.Bounds.Height ), 0, 1 ) )
        {
            OffBand = place?.Below is not null,
            SpaceLeft = place is null && target.Top > top ? Math.Clamp( ( target.Top - top ) / SpaceBefore( target.Top, held.Select( entry => entry.Control ) ), 0, 1 ) : 0
        };
    }

    /// <summary>The height between a place and the end of the text before it, such as the rest of a sheet.</summary>
    public double SpaceBefore( double top, IEnumerable<Control> blocks ) =>
        top - blocks.Select( block => TopOf( block ) + block.Bounds.Height ).Where( end => end <= top ).DefaultIfEmpty().Max();

    private double TopOf( Control block ) => block.TranslatePoint( default, this )?.Y ?? 0;

    /// <summary>
    /// The first flow item in reading order that the viewport shows, and how far into it the viewport starts.
    /// In columns a later column's block can stand higher than an earlier one's, so reading order decides, not height.
    /// </summary>
    private ReadingPlace? ViewedPlace()
    {
        if ( _restoredPlace is { } restored )
            return restored;
        if ( _readingViewport is not { } scroll )
            return null;
        var top = scroll.Offset.Y;
        var bottom = top + scroll.Viewport.Height;
        var item = _positions.FindIndex( position => position.Bottom > top && position.Top < bottom );
        if ( item < 0 )
            return null;
        var shown = _positions[ item ];
        var onBand = _bands.Count == 0 || _bands.Any( band => Math.Abs( band - _bands[ 0 ] - top ) < ReadingScreens.Tolerance );
        return new( item,
            Math.Clamp( ( top - shown.Top ) / Math.Max( 1, shown.Height ), 0, 1 ),
            onBand ? null : Math.Max( 0, shown.Top - top ) );
    }

    private double TopOf( ReadingPlace place ) => _positions[ place.Item ].Top + place.Share * _positions[ place.Item ].Height;

    /// <summary>The offset at which the viewport shows a place as the reader saw it.</summary>
    private double OffsetOf( ReadingPlace place ) => Math.Max( 0, place.Below is { } below ? TopOf( place ) - below : BandOffset( TopOf( place ) ) );

    /// <summary>The offset that shows the band of reading columns from its top, if a place of the flow is on the band's first screen; otherwise the place itself.</summary>
    private double BandOffset( double place )
    {
        if ( _bands.Count == 0 || _readingViewport is not { } scroll )
            return place;
        var band = _bands.Where( top => top <= place + ReadingScreens.Tolerance ).DefaultIfEmpty( _bands[ 0 ] ).Last() - _bands[ 0 ];
        return place < band + scroll.Viewport.Height ? band : place;
    }

    /// <summary>
    /// When a new layout moves the text that the viewport showed, that text is brought back there, so a resize or a loaded picture
    /// keeps the reader's place rather than the scroll distance.
    /// </summary>
    private void KeepReadingPlace( ReadingPlace? viewed, ( int Count, double Width ) layout )
    {
        // A resize can lay the columns out several times before the place is restored; the first place is the reader's.
        if ( _pendingPlace is null && viewed is { } place && _columnLayout is { } previous && Moved() )
        {
            _pendingPlace = place;
        }

        _columnLayout = layout;
        return;

        bool Moved() => previous.Count != layout.Count || !LayoutValue.Unchanged( previous.Width, layout.Width )
            || _bands.Count > 0 && _readingViewport is { } scroll && Math.Abs( OffsetOf( place ) - scroll.Offset.Y ) > ReadingScreens.Tolerance;
    }

    private void RestoreReadingPlace()
    {
        var pending = _pendingPlace;
        _pendingPlace = null;
        if ( pending is { } place && place.Item < _positions.Count && _readingViewport is { } scroll )
        {
            Show( scroll, place );
        }
    }

    /// <summary>
    /// Shows the given share of a block at the top of the viewport. In reading columns the whole band that holds it is shown, unless the reader had left the bands.
    /// Where the text does not lead, the first place on a sheet is shown from the edge of the sheet, so a reader at the beginning of the book or of a page stays there (#414).
    /// A viewport that the margin would fill for the most part, as on a phone that is held sideways, begins with the place itself.
    /// </summary>
    public void ShowBlock( ScrollViewer scroll, Control block, double fraction, bool offBand )
    {
        var item = block.GetSelfAndVisualAncestors().OfType<Control>().Select( Children.IndexOf ).First( index => index >= 0 ) - DecoratorCount;
        if ( item >= _positions.Count )
            return;
        var top = ( block.TranslatePoint( default, this )?.Y ?? 0 ) + fraction * block.Bounds.Height;
        if ( !offBand && fraction <= 0 && !TextLeads && SheetEdge( item, block ) is { } edge && top - edge < scroll.Viewport.Height / 2 )
        {
            scroll.Offset = scroll.Offset.WithY( edge );
            return;
        }

        Show( scroll, new( item, ( top - _positions[ item ].Top ) / Math.Max( 1, _positions[ item ].Height ), offBand ? 0 : null ) );
    }

    /// <summary>The offset that shows a sheet from its edge when this place is the first one on it.</summary>
    private double? SheetEdge( int item, Control place )
    {
        var content = Children[ item + DecoratorCount ];
        var sheet = _papers.FindLast( paper => paper.Top <= _positions[ item ].Top );
        if ( item > 0 && _positions[ item - 1 ].Top >= sheet.Top )
            return null;
        var first = content.GetSelfAndVisualDescendants().OfType<Control>().Select( control => control.Tag ).FirstOrDefault( tag => tag is DocumentLocation );
        return ReferenceEquals( content, place ) || Equals( first, place.Tag ) ? sheet.Top - _papers[ 0 ].Top : null;
    }

    private void Show( ScrollViewer scroll, ReadingPlace place )
    {
        var offset = OffsetOf( place );
        scroll.Offset = scroll.Offset.WithY( offset );
        if ( _bands.Count > 0 && LayoutValue.Unchanged( offset, scroll.Offset.Y ) )
        {
            _restoredPlace = place;
        }
    }

    /// <summary>Shows the next screen of the text, or the previous one for a negative direction; false when the text ends in that direction.</summary>
    public bool TurnScreen( int direction )
    {
        if ( _readingViewport is not { } scroll )
            return false;
        ReadingScreens screens = new( Parts(), scroll.Viewport.Height, CutBy );
        if ( ( direction < 0 ? screens.Before( scroll.Offset.Y ) : screens.After( scroll.Offset.Y ) ) is not { } offset )
            return false;
        scroll.Offset = scroll.Offset.WithY( offset );
        return true;
    }

    /// <summary>What a reader turns to from the top: the bands of reading columns or the sheets; a continuous flow in one column is a single part.</summary>
    private ReadingPart[] Parts()
    {
        double[] tops = _bands.Count > 0 ? [ .. _bands ] : [ .. _papers.Select( paper => paper.Top ) ];
        var ends = new double[ tops.Length ];
        var part = 0;
        foreach ( var position in _positions )
        {
            while ( part + 1 < tops.Length && position.Top >= tops[ part + 1 ] )
            {
                part ++;
            }

            ends[ part ] = Math.Max( ends[ part ], position.Bottom );
        }

        return [ .. tops.Zip( ends, ( top, end ) => new ReadingPart( top - tops[ 0 ], end ) ) ];
    }

    /// <summary>The lines of text and the pictures that a horizontal edge cuts, from the top of the highest one to the bottom of the lowest one.</summary>
    private ( double Top, double Bottom )? CutBy( double edge )
    {
        var cut = _positions.Index()
            .Where( entry => IsCut( ( entry.Item.Top, entry.Item.Bottom ) ) )
            .SelectMany( entry => Children[ entry.Index + DecoratorCount ].GetSelfAndVisualDescendants() )
            .SelectMany( LinesOf )
            .Where( IsCut )
            .ToArray();
        return cut.Length == 0 ? null : ( cut.Min( line => line.Top ), cut.Max( line => line.Bottom ) );

        bool IsCut( ( double Top, double Bottom ) line ) => line.Top < edge - ReadingScreens.Tolerance && line.Bottom > edge + ReadingScreens.Tolerance;
    }

    /// <summary>The lines of a shown text, or a shown picture as one line.</summary>
    private IEnumerable<( double Top, double Bottom )> LinesOf( Visual visual )
    {
        if ( visual is not ( TextBlock or Image ) || !visual.IsEffectivelyVisible || visual.TranslatePoint( default, this ) is not { Y: var top } )
        {
            yield break;
        }
        if ( visual is not TextBlock text )
        {
            yield return ( top, top + visual.Bounds.Height );
            yield break;
        }

        top += text.Padding.Top;
        foreach ( var line in text.TextLayout.TextLines )
        {
            yield return ( top, top + line.Height );
            top += line.Height;
        }
    }

    /// <summary>The page keys turn whole screens, so they cut no line and reading columns stay where their bands begin.</summary>
    protected override void OnKeyDown( KeyEventArgs e )
    {
        base.OnKeyDown( e );
        if ( e is { Handled: false, Key: Key.PageUp or Key.PageDown, KeyModifiers: KeyModifiers.None } )
        {
            e.Handled = TurnScreen( e.Key == Key.PageUp ? - 1 : 1 );
        }
    }

    private TextBox? _returned;

    /// <summary>
    /// Leaves the page where it is although a paragraph gets the focus back (#709). Its text box asks for its caret once more after the next frame, and that request counts for nothing.
    /// </summary>
    public void KeepPlaceFrom( TextBox editor )
    {
        _returned = editor;
        Dispatcher.UIThread.Post( () => _returned = null, DispatcherPriority.Background );
    }

    /// <summary>A place outside the viewport, such as a search result or the caret, is shown with its whole band, so the columns beside it are not cut.</summary>
    private void ShowWholeBand( object? sender, RequestBringIntoViewEventArgs e )
    {
        if ( _returned?.IsVisualAncestorOf( e.TargetObject ) == true )
        {
            e.Handled = true;
            return;
        }

        if ( _bands.Count == 0 || _readingViewport is not { } scroll || e.TargetObject?.TranslatePoint( e.TargetRect.TopLeft, this ) is not { Y: var top } )
            return;
        if ( top < scroll.Offset.Y || top + e.TargetRect.Height > scroll.Offset.Y + scroll.Viewport.Height )
        {
            scroll.Offset = scroll.Offset.WithY( BandOffset( top ) );
        }
    }
}
