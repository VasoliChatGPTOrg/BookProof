using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using BookProof.Core;

namespace BookProof.App;

/// <summary>View-only paper geometry: source documents never acquire pagination markup.</summary>
public sealed class DocumentFlowPanel:Panel
{
    public static readonly StyledProperty<IBrush?> PaperProperty = AvaloniaProperty.Register<DocumentFlowPanel, IBrush?>( nameof( Paper ) );
    public static readonly StyledProperty<IBrush?> EdgeProperty = AvaloniaProperty.Register<DocumentFlowPanel, IBrush?>( nameof( Edge ) );
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<DocumentFlowPanel, IBrush?>( nameof( Ink ) );
    public static readonly StyledProperty<IBrush?> ChangeAccentProperty = AvaloniaProperty.Register<DocumentFlowPanel, IBrush?>( nameof( ChangeAccent ) );
    public IBrush? ChangeAccent
    {
        get=>GetValue( ChangeAccentProperty ); set=>SetValue( ChangeAccentProperty, value );
    }
    internal Control? SelectedChangeBlock
    {
        get; private set;
    }
    internal void SelectChangeBlock( Control? child )
    {
        SelectedChangeBlock = child;
        _backdrop.InvalidateVisual( );
    }
    internal Control? SelectedElementBlock
    {
        get; private set;
    }
    internal void SelectElementBlock( Control? child )
    {
        SelectedElementBlock = child;
        _backdrop.InvalidateVisual( );
    }
    public IBrush? Paper
    {
        get=>GetValue( PaperProperty ); set=>SetValue( PaperProperty, value );
    }
    public IBrush? Edge
    {
        get=>GetValue( EdgeProperty ); set=>SetValue( EdgeProperty, value );
    }
    public IBrush? Ink
    {
        get=>GetValue( InkProperty ); set=>SetValue( InkProperty, value );
    }
    public DocumentFlow Flow
    {
        get; init;
    }
    public DocumentPresentation Presentation
    {
        get; init;
    } = new( );
    private readonly PageBackdrop _backdrop;
    public DocumentFlowPanel( )
    {
        _backdrop = new PageBackdrop( this )
        {
            IsHitTestVisible = false
        };
        Children.Add( _backdrop );
    }
    private readonly List<Rect> _papers = [ ];
    private readonly List<Rect> _positions = [ ];
    public int PageCount=>_papers.Count;
    internal int? SheetAt( double y )=>Flow == DocumentFlow.Pages && _papers.Count > 0 ? Math.Clamp( _papers.FindLastIndex( p=>p.Top <= y ) + 1, 1, _papers.Count ):null;
    internal Rect FirstTextBounds=>_positions.FirstOrDefault( );
    private const double Gap = 18;
    protected override Size MeasureOverride( Size availableSize )
    {
        _papers.Clear( );
        _positions.Clear( );
        var settings = DocumentPresentation.Normalize( Presentation );
        var width = settings.FitToPane ? Math.Min( settings.Width, Math.Max( 180, double.IsFinite( availableSize.Width ) ? availableSize.Width - 16:settings.Width ) ):settings.Width;
        var viewport = double.IsFinite( availableSize.Width ) ? Math.Max( width + 16, availableSize.Width ):width + 16;
        var left = ( viewport - width ) / 2;
        var pageHeight = width * settings.Height / settings.Width;
        var insetTop = Math.Min( settings.Top, pageHeight * .3 );
        var insetBottom = Math.Min( settings.Bottom, pageHeight * .3 );
        var insetLeft = Math.Min( settings.Left, width * .3 );
        var insetRight = Math.Min( settings.Right, width * .3 );
        var top = 8d;
        var cursor = top + insetTop;
        var start = top;
        var currentHeight = pageHeight;
        foreach ( var child in Children.Skip( 1 ) )
        {
            child.Measure( new Size( width - insetLeft - insetRight, double.PositiveInfinity ) );
            var h = child.DesiredSize.Height;
            if ( Flow == DocumentFlow.Pages && cursor > start + insetTop && cursor + h > start + currentHeight - insetBottom - 22 )
            {
                _papers.Add( new Rect( left, start, width, currentHeight ) );
                start += currentHeight + Gap;
                cursor = start + insetTop;
                currentHeight = pageHeight;
            }
            // A nonbreaking table/paragraph can be taller than a normal sheet; retain its content.
            if ( Flow == DocumentFlow.Pages )
            {
                currentHeight = Math.Max( currentHeight, h + insetTop + insetBottom + 22 );
            }

            _positions.Add( new Rect( left + insetLeft, cursor, width - insetLeft - insetRight, h ) );
            cursor += h + 12;
        }
        var lastHeight = Flow == DocumentFlow.Pages ? currentHeight:Math.Max( 100, cursor - start + insetBottom );
        _papers.Add( new Rect( left, start, width, lastHeight ) );
        return new Size( viewport, start + lastHeight + 8 );
    }
    protected override Size ArrangeOverride( Size finalSize )
    {
        _backdrop.Arrange( new Rect( finalSize ) );
        for ( var i = 1; i < Children.Count && i - 1 < _positions.Count; i ++ )
        {
            Children[ i ].Arrange( _positions[ i - 1 ] );
        }

        _backdrop.InvalidateVisual( );
        return finalSize;
    }
    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == PaperProperty || change.Property == EdgeProperty || change.Property == InkProperty || change.Property == ChangeAccentProperty )
        {
            _backdrop?.InvalidateVisual( );
        }
    }
    private sealed class PageBackdrop( DocumentFlowPanel owner ):Control
    {
        public override void Render( DrawingContext context )=>owner.DrawPaper( context );
    }
    private void DrawPaper( DrawingContext context )
    {
        for ( var i = 0; i < _papers.Count; i ++ )
        {
            var p = _papers[ i ];
            context.DrawRectangle( Paper, Edge == null ? null:new Pen( Edge, 1 ), p, 3, 3 );
            if ( Flow != DocumentFlow.Pages )
                continue;
            var number = new FormattedText( ( i + 1 ).ToString( ), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Ink );
            context.DrawText( number, new Point( p.X + ( p.Width - number.Width ) / 2, p.Bottom - 22 ) );
        }
        var selected = SelectedChangeBlock == null ? - 1:Children.IndexOf( SelectedChangeBlock ) - 1;
        if ( selected >= 0 && selected < _positions.Count && ChangeAccent != null )
        {
            var bounds = _positions[ selected ];
            context.DrawRectangle( ChangeAccent, null, new Rect( bounds.X - 10, bounds.Y, 3, Math.Max( 12, bounds.Height ) ), 1, 1 );
        }
        var element = SelectedElementBlock == null ? - 1:Children.IndexOf( SelectedElementBlock ) - 1;
        if ( element >= 0 && element < _positions.Count && ChangeAccent != null )
        {
            context.DrawRectangle( null, new Pen( ChangeAccent, 1 ), _positions[ element ].Inflate( 4 ), 2, 2 );
        }
    }
}
