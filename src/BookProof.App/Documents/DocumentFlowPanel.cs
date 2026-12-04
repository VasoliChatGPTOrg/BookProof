using Avalonia.VisualTree;
using System.Globalization;
using Vipl.BookProof.App.Documents.Guides;
using Vipl.BookProof.App.Shell.Geometry;

namespace Vipl.BookProof.App.Documents;

/// <summary>
/// View-only paper geometry: source documents never acquire pagination markup. In the Pages flow a sheet starts only at a flow
/// item that holds one of the book's own printed page markers: a page that begins inside a paragraph opens its sheet with that
/// paragraph and its exact break is drawn in it. A book without markers stays one sheet.
/// </summary>
public sealed partial class DocumentFlowPanel : Panel
{
    internal List<DeferredDesignParagraph> DeferredBlocks { get; } = [];

    /// <summary>The book's printed page markers in document order.</summary>
    internal List<PrintedPageMark> PrintedMarks { get; } = [];

    [ StyledProperty ]
    public partial IBrush? ChangeAccent { get; set; }

    internal Control? SelectedChangeBlock { get; private set; }

    internal void SelectChangeBlock( Control? child )
    {
        SelectedChangeBlock = child;
        _backdrop.InvalidateVisual();
    }

    internal Control? SelectedElementBlock { get; private set; }

    internal void SelectElementBlock( Control? child )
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
    internal DesignAlignment? ComparisonAlignment { get; init; }

    internal int FlowItemCount => Children.Count - DecoratorCount;

    internal bool IsComparisonAnchor( Control child ) => ComparisonAlignment?.IsPaired( Children.IndexOf( child ) - DecoratorCount ) == true;

    private double? _sharedViewportWidth;

    internal bool SetSharedViewportWidth( double width )
    {
        if ( _sharedViewportWidth is { } shared && LayoutValue.Unchanged( shared, width ) )
            return false;
        _sharedViewportWidth = width;
        InvalidateMeasure();
        return true;
    }

    [ StyledProperty ]
    public partial bool ShowBlockBoundaries { get; set; }

    internal const string BoundaryClass = "studio-design-block-boundary";
    private const int DecoratorCount = 2;
    private readonly PageBackdrop _backdrop;
    private readonly BlockBoundaryOverlay _boundaries;

    internal IEnumerable<Rect> BlockBoundaries => Children
        .Skip( DecoratorCount )
        .SelectMany( child => child.GetSelfAndVisualDescendants().OfType<Control>() )
        .Where( child => child.IsEffectivelyVisible && child.Classes.Contains( BoundaryClass ) )
        .Select( BoundsInPaper ).OfType<Rect>().Where( bounds => bounds.Width > 1 && bounds.Height > 1 );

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
    }

    private readonly List<Rect> _papers = [];
    private readonly List<string?> _sheetLabels = [];
    private readonly List<Rect> _positions = [];
    private double _columnLeft, _columnRight, _paragraphGap;

    public int PageCount => _papers.Count;

    /// <summary>The printed page label each sheet opens with; a sheet before the book's first marker has none.</summary>
    internal IReadOnlyList<string?> SheetLabels => _sheetLabels;

    internal int? SheetAt( double y ) => Flow == DocumentFlow.Pages && _papers.Count > 0 ? Math.Clamp( _papers.FindLastIndex( p => p.Top <= y ) + 1, 1, _papers.Count ) : null;

    internal Rect FirstTextBounds => _positions.FirstOrDefault();

    protected override Size MeasureOverride( Size availableSize )
    {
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
        var width = _sharedViewportWidth is { } shared
            ? Math.Min( settings.Width, Math.Max( 1, shared - spreadInset ) )
            : settings.FitToPane ? Math.Min( settings.Width, Math.Max( minimumFitWidth, double.IsFinite( availableSize.Width ) ? availableSize.Width - spreadInset : settings.Width ) ) : settings.Width;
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
        var lastHeight = Flow == DocumentFlow.Pages ? SheetHeight( start, cursor ) : Math.Max( StudioLayout.Number( "Paper.MinimumContinuousHeight", this ), cursor - start + insetBottom );
        _papers.Add( new Rect( left, start, width, lastHeight ) );
        var alignmentHeight = ComparisonAlignment?.Apply( _positions, _papers ) ?? 0;
        return new Size( viewport, start + lastHeight + outerInset + alignmentHeight );

        // A printed page holds all of its content, however tall, and is never shorter than the presentation's sheet.
        double SheetHeight( double top, double end ) => Math.Max( pageHeight, end - top + insetBottom + footer );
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
        for ( var i = 0; i < _positions.Count; i ++ )
        {
            Children[ i + DecoratorCount ].Arrange( _positions[ i ] );
        }
        _boundaries.InvalidateVisual();

        _backdrop.InvalidateVisual();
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
            context.DrawRectangle( Paper, Edge is null ? null : new Pen( Edge, 1 ), p, radius, radius );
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
        if ( ChangeAccent is not null && BoundsInPaper( SelectedChangeBlock ) is { } bounds )
        {
            context.DrawRectangle( ChangeAccent, null, new Rect( bounds.X - 10, bounds.Y, 3, Math.Max( 12, bounds.Height ) ), 1, 1 );
        }
        if ( ChangeAccent is not null && BoundsInPaper( SelectedElementBlock ) is { } element )
        {
            context.DrawRectangle( null, new Pen( ChangeAccent, 1 ), element.Inflate( 4 ), 2, 2 );
        }
    }

    private Rect? BoundsInPaper( Control? control ) => control is not null && control.TranslatePoint( default, this ) is { } origin
        ? new( origin, control.Bounds.Size ) : null;

    /// <summary>
    /// Where a printed page break falls: in the paragraph gap above a block it opens, otherwise at the top of the rendered line
    /// that holds its text offset. A paragraph that is not realized places it by its share of the paragraph's text.
    /// </summary>
    internal PrintedBreakPosition? BreakPosition( PrintedPageMark mark )
    {
        if ( mark.Block.TranslatePoint( default, this ) is not { } origin )
            return null;
        var offset = mark.Break.TextOffset;
        if ( offset == 0 )
            return new( origin.Y - _paragraphGap / 2, null, 0 );
        var block = mark.Block is DeferredDesignParagraph deferred ? deferred.Child : mark.Block;
        if ( EditableDesignParagraph.DisplayOf( block ) is { } display && display.TranslatePoint( default, this ) is { } text )
        {
            var length = DesignTextSelection.Length( display );
            var line = display.TextLayout.HitTestTextPosition( DesignTextSelection.DisplayOffset( display, Math.Clamp( offset, 0, length ) ) );
            return new( text.Y + display.Padding.Top + line.Top, text.X + display.Padding.Left + line.X, line.Height );
        }

        return new( origin.Y + mark.Block.Bounds.Height * Math.Clamp( offset / ( double ) Math.Max( 1, mark.BlockTextLength ), 0, 1 ), null, 0 );
    }
}
