using System.Globalization;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// View-only paper geometry: source documents never acquire pagination markup. In the Pages flow a sheet starts only at a flow
/// item that holds one of the book's own printed page markers: a page that begins inside a paragraph opens its sheet with that
/// paragraph and its exact break is drawn in it. A book without markers stays one sheet.
/// </summary>
public sealed partial class DocumentFlowPanel : Panel
{
    public List<DeferredDesignParagraph> DeferredBlocks { get; } = [];

    /// <summary>The book's printed page markers in document order.</summary>
    public List<PrintedPageMark> PrintedMarks { get; } = [];

    [ StyledProperty ]
    public partial IBrush? ChangeAccent { get; set; }

    public Control? SelectedChangeBlock { get; private set; }

    public void SelectChangeBlock( Control? child )
    {
        SelectedChangeBlock = child;
        _backdrop.InvalidateVisual();
    }

    public Control? SelectedElementBlock { get; private set; }

    public void SelectElementBlock( Control? child )
    {
        SelectedElementBlock = child;
        _backdrop.InvalidateVisual();
    }

    [ StyledProperty ]
    public partial IBrush? Paper { get; set; }

    [ StyledProperty ]
    public partial IBrush? Edge { get; set; }

    [ StyledProperty ]
    public partial IBrush? Ink { get; set; }

    public DocumentFlow Flow { get; init; }
    public PageBreakDisplay PageBreaks { get; init; }
    public DocumentPresentation Presentation { get; init; } = new();

    /// <summary>Whether the book's pages progress from the right, so reading columns are ordered from the right (#618).</summary>
    public bool PagesProgressRightToLeft { get; init; }
    public DesignAlignment? ComparisonAlignment { get; init; }

    public int FlowItemCount => Children.Count - DecoratorCount;

    public bool IsComparisonAnchor( Control child ) => ComparisonAlignment?.IsPaired( Children.IndexOf( child ) - DecoratorCount ) == true;

    private double? _sharedViewportWidth;

    public bool SetSharedViewportWidth( double width )
    {
        if ( _sharedViewportWidth is { } shared && LayoutValue.Unchanged( shared, width ) )
            return false;
        _sharedViewportWidth = width;
        InvalidateMeasure();
        return true;
    }

    [ StyledProperty ]
    public partial bool ShowBlockBoundaries { get; set; }

    private const int DecoratorCount = 3;
    private readonly PageBackdrop _backdrop;
    private readonly BlockBoundaryOverlay _boundaries;

    /// <summary>The reader's ink over the whole page (#439).</summary>
    public InkLayer InkLayer { get; } = new()
    {
        ZIndex = 2
    };

    public IEnumerable<Rect> BlockBoundaries => Children
        .Skip( DecoratorCount )
        .SelectMany( child => child.GetSelfAndVisualDescendants().OfType<Control>() )
        .Where( child => child.IsEffectivelyVisible && child.Classes.Contains( StudioClasses.Markers.DesignBlockBoundary ) )
        .Select( BoundsInPaper ).OfType<Rect>().Where( bounds => bounds is { Width: > 1, Height: > 1 } );

    public DocumentFlowPanel()
    {
        _backdrop = new PageBackdrop( this )
        {
            IsHitTestVisible = false
        };
        _boundaries = new BlockBoundaryOverlay( this )
        {
            IsHitTestVisible = false,
            ZIndex = 1
        };
        Children.Add( _backdrop );
        Children.Add( _boundaries );
        Children.Add( InkLayer );
    }

    private readonly List<Rect> _papers = [];
    private readonly List<string?> _sheetLabels = [];
    private readonly List<Rect> _positions = [];
    private double _columnLeft, _columnRight, _paragraphGap;

    public int PageCount => _papers.Count;

    /// <summary>The printed page label each sheet opens with; a sheet before the book's first marker has none.</summary>
    public IReadOnlyList<string?> SheetLabels => _sheetLabels;

    public int? SheetAt( double y ) => Flow == DocumentFlow.Pages && _papers.Count > 0 ? Math.Clamp( _papers.FindLastIndex( p => p.Top <= y ) + 1, 1, _papers.Count ) : null;

    public Rect FirstTextBounds => _positions.FirstOrDefault();

    protected override Size MeasureOverride( Size availableSize )
    {
        var anchor = ReadingAnchor();
        _papers.Clear();
        _sheetLabels.Clear();
        _positions.Clear();
        ComparisonAlignment?.BeginMeasure();
        var settings = DocumentPresentation.Normalize( Presentation );
        var outerInset = StudioLayout.Number( "Paper.OuterInset", this );
        var spreadInset = outerInset * 2;
        var minimumFitWidth = StudioLayout.Number( "Paper.MinimumFitWidth", this );
        var footer = StudioLayout.Number( "Paper.FooterHeight", this );
        var paragraphGap = _paragraphGap = StudioLayout.Number( "Paper.ParagraphGap", this );
        var pageGap = StudioLayout.Number( "Paper.SheetGap", this );
        // Columns widen a fitted paper up to one preferred text width per column; a fixed paper keeps its width and divides it.
        var columned = Flow == DocumentFlow.Continuous && ComparisonAlignment is null && settings.Columns != 1;
        if ( !columned )
        {
            _columnLayout = null;
        }

        var widest = columned && settings.FitToPane ? settings.Width * DocumentPresentation.MaximumColumns : settings.Width;
        var width = _sharedViewportWidth is { } shared
            ? Math.Min( settings.Width, Math.Max( 1, shared - spreadInset ) )
            : settings.FitToPane ? Math.Min( widest, Math.Max( minimumFitWidth, double.IsFinite( availableSize.Width ) ? availableSize.Width - spreadInset : settings.Width ) ) : settings.Width;
        var notes = LeftNoteMargin + RightNoteMargin;
        var viewport = double.IsFinite( availableSize.Width ) ? Math.Max( width + spreadInset + notes, availableSize.Width ) : width + spreadInset + notes;
        var left = LeftNoteMargin + ( viewport - notes - width ) / 2;
        var pageHeight = width * settings.Height / settings.Width;
        var insetTop = Math.Min( settings.Top, pageHeight * DocumentPresentation.MaximumMarginFraction );
        var insetBottom = Math.Min( settings.Bottom, pageHeight * DocumentPresentation.MaximumMarginFraction );
        var insetLeft = Math.Min( settings.Left, width * DocumentPresentation.MaximumMarginFraction );
        var insetRight = Math.Min( settings.Right, width * DocumentPresentation.MaximumMarginFraction );
        _columnLeft = left + insetLeft;
        _columnRight = left + width - insetRight;
        var openings = SheetOpenings();
        var start = outerInset;
        var cursor = start + insetTop;
        _sheetLabels.Add( null );
        if ( columned && ReadingColumnsFor( settings.Columns, width - insetLeft - insetRight, cursor, outerInset * 2 + insetTop + insetBottom, pageHeight ) is { } columns )
        {
            foreach ( var child in Children.Skip( DecoratorCount ) )
            {
                child.Measure( new Size( columns.ColumnWidth, double.PositiveInfinity ) );
                _positions.Add( columns.Place( child.DesiredSize.Height ) );
            }

            KeepReadingAnchor( anchor, ( columns.Count, columns.ColumnWidth ) );

            var columnsHeight = Math.Max( StudioLayout.Number( "Paper.MinimumContinuousHeight", this ), columns.Bottom - start + insetBottom );
            _papers.Add( new Rect( left, start, width, columnsHeight ) );
            return new Size( viewport, start + columnsHeight + outerInset );
        }

        foreach ( var child in Children.Skip( DecoratorCount ) )
        {
            child.Measure( new Size( width - insetLeft - insetRight, double.PositiveInfinity ) );
            var h = child.DesiredSize.Height;
            if ( openings.TryGetValue( child, out var label ) )
            {
                if ( cursor > start + insetTop )
                {
                    var height = SheetHeight( start, cursor );
                    _papers.Add( new Rect( left, start, width, height ) );
                    _sheetLabels.Add( null );
                    start += height + pageGap;
                    cursor = start + insetTop;
                }
                _sheetLabels[ ^ 1 ] ??= label;
            }

            ComparisonAlignment?.RecordSheet( _sheetLabels.Count - 1 );
            _positions.Add( new Rect( _columnLeft, cursor, width - insetLeft - insetRight, h ) );
            cursor += h + paragraphGap;
        }
        if ( columned )
        {
            // A pane too narrow for two columns still reflows the reading columns, so the reader's place is kept as well.
            KeepReadingAnchor( anchor, ( 1, width - insetLeft - insetRight ) );
        }

        var lastHeight = Flow == DocumentFlow.Pages ? SheetHeight( start, cursor ) : Math.Max( StudioLayout.Number( "Paper.MinimumContinuousHeight", this ), cursor - start + insetBottom );
        _papers.Add( new Rect( left, start, width, lastHeight ) );
        var alignmentHeight = ComparisonAlignment?.Apply( _positions, _papers ) ?? 0;
        return new Size( viewport, start + lastHeight + outerInset + alignmentHeight );

        // A printed page holds all of its content, however tall, and is never shorter than the presentation's sheet.
        double SheetHeight( double top, double end ) => Math.Max( pageHeight, end - top + insetBottom + footer );
    }

    /// <summary>
    /// The reading columns of a continuous flow, or none when the text width holds only one. A band is as tall as the reading
    /// viewport less the paper's insets, so a full band reads without scrolling; before the viewport is known it is one sheet.
    /// </summary>
    private ReadingColumns? ReadingColumnsFor( int requested, double textWidth, double top, double insets, double sheetHeight )
    {
        var gap = StudioLayout.Number( "Paper.ColumnGap", this );
        var count = ReadingColumns.CountFor( requested, textWidth, gap, DocumentPresentation.MinimumDimension, StudioLayout.Number( "Paper.AutomaticColumnWidth", this ) );
        if ( count == 1 )
            return null;
        var viewport = _readingViewport?.Viewport.Height ?? 0;
        var band = viewport > insets ? viewport - insets : sheetHeight;
        return ReadingColumns.Start( count, _columnLeft, textWidth, gap, top, band, _paragraphGap, PagesProgressRightToLeft );
    }

    private ScrollViewer? _readingViewport;

    /// <summary>The column count and width of the last column layout; a different one moves the reading text.</summary>
    private ( int Count, double Width )? _columnLayout;

    private ( int Index, double Fraction )? _pendingAnchor;
    private ( Control Block, double Fraction )? _restoredColumn;

    /// <summary>Read the leading column or the first visible block in a scrolling chapter.</summary>
    public ReadingPosition? ReadPosition( double offset, IEnumerable<( ( string Path, int Index ) Key, Control Value )> blocks )
    {
        if ( ReadColumn() is { } column )
            return column;
        var target = blocks
            .Where( entry => entry.Value.GetVisualAncestors().Contains( this ) )
            .Select( entry => ( entry.Key, Control: entry.Value, Top: entry.Value.TranslatePoint( default, this )?.Y ?? 0 ) )
            .Where( entry => entry.Top + entry.Control.Bounds.Height >= offset )
            .OrderBy( entry => entry.Top ).FirstOrDefault();
        if ( target.Control is null )
            return null;
        var location = ( DocumentLocation ) target.Control.Tag!;
        return new( location with
        {
            BlockIndex = target.Key.Index,
            SourceOffset = null
        },
            Math.Clamp( ( offset - target.Top ) / Math.Max( 1, target.Control.Bounds.Height ), 0, 1 ) );
    }

    /// <summary>Use the same paragraph for resize and zoom. A later column can start higher than the first one.</summary>
    private ReadingPosition? ReadColumn()
    {
        if ( _columnLayout is not { Count: > 1 } || ReadingAnchor() is not { } anchor )
            return null;
        if ( Children[ anchor.Index + DecoratorCount ].Tag is not DocumentLocation { BlockIndex: not null } location )
            return null;
        return new( location with
        {
            SourceOffset = null
        }, anchor.Fraction );
    }

    /// <summary>Two columns can begin at the same height. Retain the restored paragraph until the reader scrolls.</summary>
    public void RememberColumnBlock( Control block, double fraction )
    {
        if ( _columnLayout is { Count: > 1 } )
        {
            _restoredColumn = ( block, fraction );
        }
    }

    /// <summary>
    /// The first flow item in reading order that shows at the top of the viewport, and how far into it the viewport starts.
    /// In columns a later column's block can stand higher than an earlier one's, so reading order decides, not height.
    /// </summary>
    private ( int Index, double Fraction )? ReadingAnchor()
    {
        if ( _readingViewport is not { } scroll || _positions.Count == 0 )
            return null;
        if ( _restoredColumn is { } kept && Children.IndexOf( kept.Block ) - DecoratorCount is >= 0 and var previous && previous < _positions.Count )
            return ( previous, kept.Fraction );
        var top = scroll.Offset.Y;
        var bottom = top + scroll.Viewport.Height;
        var index = _positions.FindIndex( position => position.Bottom > top && position.Top < bottom );
        return index < 0 ? null : ( index, Math.Clamp( ( top - _positions[ index ].Top ) / Math.Max( 1, _positions[ index ].Height ), 0, 1 ) );
    }

    /// <summary>
    /// When a new width changes the columns, the block that was read at the top of the viewport is brought back there, so a
    /// resize keeps the reader's place rather than the scroll distance.
    /// </summary>
    private void KeepReadingAnchor( ( int Index, double Fraction )? anchor, ( int Count, double Width ) layout )
    {
        // A resize can lay the columns out several times before the anchor is restored; the first anchor is the reader's.
        if ( _pendingAnchor is null && _columnLayout is { } previous && ( previous.Count != layout.Count || !LayoutValue.Unchanged( previous.Width, layout.Width ) )
            && anchor is { } kept && kept.Index < _positions.Count )
        {
            _pendingAnchor = kept;
        }

        _columnLayout = layout;
    }

    private void RestoreReadingAnchor()
    {
        if ( _pendingAnchor is not { } anchor || _readingViewport is not { } scroll || anchor.Index >= _positions.Count )
            return;
        _pendingAnchor = null;
        var position = _positions[ anchor.Index ];
        var top = Math.Max( 0, position.Top + anchor.Fraction * position.Height );
        scroll.Offset = scroll.Offset.WithY( top );
        if ( LayoutValue.Unchanged( top, scroll.Offset.Y ) )
        {
            RememberColumnBlock( Children[ anchor.Index + DecoratorCount ], anchor.Fraction );
        }
    }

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
        _restoredColumn = null;
        base.OnDetachedFromVisualTree( e );
    }

    /// <summary>Column bands follow the viewport's height, so a taller or shorter window lays the columns out again.</summary>
    private void OnReadingViewportChanged( object? sender, AvaloniaPropertyChangedEventArgs change )
    {
        if ( change.Property == ScrollViewer.OffsetProperty && !LayoutValue.Unchanged( change.GetOldValue<Vector>().Y, change.GetNewValue<Vector>().Y ) )
        {
            _restoredColumn = null;
        }
        if ( change.Property == ScrollViewer.ViewportProperty && change.GetOldValue<Size>().Height is var old && !LayoutValue.Unchanged( old, change.GetNewValue<Size>().Height )
            && Flow == DocumentFlow.Continuous && Presentation.Columns != 1 )
        {
            InvalidateMeasure();
        }
    }

    /// <summary>The flow items that hold a printed page marker, with the first one's label; only the Pages flow starts a sheet at them.</summary>
    private Dictionary<Control, string> SheetOpenings()
    {
        var openings = new Dictionary<Control, string>( ReferenceEqualityComparer.Instance );
        if ( Flow != DocumentFlow.Pages )
            return openings;
        foreach ( var mark in PrintedMarks )
        {
            openings.TryAdd( mark.Item, mark.Break.Label );
        }

        return openings;
    }

    protected override Size ArrangeOverride( Size finalSize )
    {
        _backdrop.Arrange( new Rect( finalSize ) );
        _boundaries.Arrange( new Rect( finalSize ) );
        InkLayer.Arrange( new Rect( finalSize ) );
        for ( var i = 0; i < _positions.Count; i ++ )
        {
            Children[ i + DecoratorCount ].Arrange( _positions[ i ] );
        }
        _boundaries.InvalidateVisual();
        InkLayer.InvalidateVisual();

        _backdrop.InvalidateVisual();
        if ( _pendingAnchor is not null )
        {
            Dispatcher.UIThread.Post( RestoreReadingAnchor, DispatcherPriority.Loaded );
        }

        return finalSize;
    }

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == PaperProperty || change.Property == EdgeProperty || change.Property == InkProperty || change.Property == ChangeAccentProperty )
        {
            _backdrop.InvalidateVisual();
        }
        if ( change.Property == InkProperty || change.Property == ShowBlockBoundariesProperty )
        {
            _boundaries.InvalidateVisual();
        }
    }

    private sealed class BlockBoundaryOverlay( DocumentFlowPanel owner ) : Control
    {
        public override void Render( DrawingContext context )
        {
            if ( !owner.ShowBlockBoundaries || owner.Ink is not { } ink )
                return;
            using var opacity = context.PushOpacity( .45 );
            var pen = new Pen( ink, 1, DashStyle.Dot );
            foreach ( var bounds in owner.BlockBoundaries )
            {
                context.DrawRectangle( null, pen, bounds.Deflate( new Thickness( 0.5 ) ) );
            }
        }
    }

    private sealed class PageBackdrop( DocumentFlowPanel owner ) : Control
    {
        public override void Render( DrawingContext context ) => owner.DrawPaper( context );
    }

    private void DrawPaper( DrawingContext context )
    {
        var radius = StudioLayout.Number( "Paper.CornerRadius", this );
        var footer = StudioLayout.Number( "Paper.FooterHeight", this );
        var fontSize = StudioLayout.Number( "Paper.NumberSize", this );
        for ( var i = 0; i < _papers.Count; i ++ )
        {
            var p = _papers[ i ];
            context.DrawRectangle( Paper, Edge is null ? null : new Pen( Edge ), p, radius, radius );
            if ( Flow != DocumentFlow.Pages || _sheetLabels.ElementAtOrDefault( i ) is not { } label )
                continue;
            var number = new FormattedText( label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, fontSize, Ink );
            context.DrawText( number, new Point( p.X + ( p.Width - number.Width ) / 2, p.Bottom - footer ) );
        }
        ComparisonAlignment?.Draw( context, _positions, Ink );

        // A sheet that opens before its page's first text already shows that page; other markers are drawn where they fall in the text.
        PrintedPageBreakPainter.Draw( context,
            this,
            PageBreaks,
            PrintedMarks
                .Where( mark => Flow != DocumentFlow.Pages || !mark.OpensItem )
                .Select( mark => ( Position: BreakPosition( mark ), mark.Break.Label ) )
                .Where( mark => mark.Position is not null )
                .Select( mark => ( mark.Position!.Value, mark.Label ) ),
            _columnLeft,
            _columnRight,
            Ink );
        DrawMarginNotes( context, _papers.Count > 0 ? _papers[ 0 ].Left : _columnLeft, _papers.Count > 0 ? _papers[ 0 ].Right : _columnRight );
        DrawSourceMarks( context );
        if ( ChangeAccent is not null && BoundsInPaper( SelectedChangeBlock ) is { } bounds )
        {
            context.DrawRectangle( ChangeAccent, null, new Rect( bounds.X - 10, bounds.Y, 3, Math.Max( 12, bounds.Height ) ), 1, 1 );
        }
        if ( ChangeAccent is not null && BoundsInPaper( SelectedElementBlock ) is { } element )
        {
            context.DrawRectangle( null, new Pen( ChangeAccent ), element.Inflate( 4 ), 2, 2 );
        }
    }

    private Rect? BoundsInPaper( Control? control ) => control?.TranslatePoint( default, this ) is { } origin
        ? new( origin, control.Bounds.Size ) : null;

    /// <summary>
    /// Where a printed page break falls: in the paragraph gap above a block it opens, otherwise at the top of the rendered line
    /// that holds its text offset. A paragraph that is not realized places it by its share of the paragraph's text.
    /// </summary>
    public PrintedBreakPosition? BreakPosition( PrintedPageMark mark ) => InColumn( mark.Item, TextBreakPosition( mark ) );

    /// <summary>In reading columns a break spans the column of the flow item that holds it.</summary>
    private PrintedBreakPosition? InColumn( Control item, PrintedBreakPosition? position )
    {
        if ( position is not { } found || _columnLayout is not { Count: > 1 } || Children.IndexOf( item ) - DecoratorCount is var index && ( index < 0 || index >= _positions.Count ) )
            return position;
        return found with
        {
            Left = _positions[ index ].Left,
            Right = _positions[ index ].Right
        };
    }

    private PrintedBreakPosition? TextBreakPosition( PrintedPageMark mark )
    {
        if ( mark.Block.TranslatePoint( default, this ) is not { } origin )
            return null;
        return mark.Break.TextOffset == 0 ? new( origin.Y - _paragraphGap / 2, null, 0 ) : LinePosition( mark.Block, origin, mark.Break.TextOffset, mark.BlockTextLength );
    }

    /// <summary>
    /// The rendered line of a block that holds a text offset, with the offset's place in it. A paragraph that is not realized places
    /// the offset by its share of the paragraph's text. Shared by the printed page breaks and the source marks (#686).
    /// </summary>
    private PrintedBreakPosition LinePosition( Control source, Point origin, int offset, int textLength )
    {
        var block = source is DeferredDesignParagraph deferred ? deferred.Child : source;
        if ( EditableDesignParagraph.DisplayOf( block ) is not { } display || display.TranslatePoint( default, this ) is not { } text )
            return new( origin.Y + source.Bounds.Height * Math.Clamp( offset / ( double ) Math.Max( 1, textLength ), 0, 1 ), null, 0 );

        var length = DesignTextSelection.Length( display );
        var line = display.TextLayout.HitTestTextPosition( DesignTextSelection.DisplayOffset( display, Math.Clamp( offset, 0, length ) ) );
        return new( text.Y + display.Padding.Top + line.Top, text.X + display.Padding.Left + line.X, line.Height );
    }
}
