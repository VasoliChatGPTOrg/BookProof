using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Input;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The block or picture that a stroke is drawn on, and the zoom of its document.</summary>
internal sealed record InkTarget( RenderedDesignDocument Document, IElement Element, Control Host, double Scale );

/// <summary>
/// The reader's ink over a whole Design page: over its text and pictures, in the gaps between them and in its margins (#439). Drawing it changes neither the
/// text nor its layout. While a tool is on, the layer takes the pointer, so nothing under it is selected or opened.
/// </summary>
public sealed class InkLayer : Control
{
    private static readonly Cursor DrawingCursor = new( StandardCursorType.Cross );

    /// <summary>One document of the page with its zoom and the strokes it shows now.</summary>
    private sealed record Sheet( RenderedDesignDocument Document, double Scale, Func<ImmutableArray<PlacedInk>> Ink );

    /// <summary>The stroke that is being drawn. It is a visual of its own, so a move of the pen does not draw the ink of the whole page again.</summary>
    private sealed class Trace : Control
    {
        public InkMark? Mark
        {
            get;
            set
            {
                field = value;
                InvalidateVisual();
            }
        }

        public override void Render( DrawingContext context ) => Mark?.Draw( context, new( 0, 0, 1, 1 ) );
    }

    private readonly List<Sheet> _sheets = [];

    private readonly Trace _trace = new()
    {
        IsHitTestVisible = false
    };

    public InkLayer()
    {
        AutomationProperties.SetName( this, DocumentSurfacesText.InkSurface );
        SetIsHoldingEnabled( this, false );
        VisualChildren.Add( _trace );
        TakesInk = false;
    }

    public bool TakesInk
    {
        get;
        set
        {
            field = value;
            IsHitTestVisible = value;
            Focusable = value;
            Cursor = value ? DrawingCursor : null;
            InvalidateVisual();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer( this );

    /// <summary>How many strokes the last drawing of the page has shown.</summary>
    public int StrokesDrawn { get; private set; }

    /// <summary>Adds a document of the page, whose strokes are asked for whenever the page is drawn.</summary>
    internal void Show( RenderedDesignDocument document, double scale, Func<ImmutableArray<PlacedInk>> ink ) => _sheets.Add( new( document, scale, ink ) );

    internal void ShowTrace( InkMark? mark ) => _trace.Mark = mark;

    /// <summary>The strokes where the page has them now, in the order they were drawn. The ink of a paragraph that is not built yet is left out.</summary>
    public IEnumerable<DrawnInk> Drawn()
    {
        foreach ( var sheet in _sheets )
        {
            foreach ( var ( stroke, host, extent ) in sheet.Ink() )
            {
                if ( InkPlacement.BoxOn( this, host, stroke.Place ) is { } box )
                {
                    yield return new( stroke, OnPage( box, extent ), sheet.Scale );
                }
            }
        }
    }

    /// <summary>The block or picture nearest to a point of the page, or null where the page shows neither.</summary>
    internal InkTarget? Nearest( Point point )
    {
        InkTarget? nearest = null;
        var least = double.PositiveInfinity;
        foreach ( var sheet in _sheets )
        {
            foreach ( var ( element, host ) in sheet.Document.InkHosts )
            {
                if ( InkPlacement.BoxOn( this, host, null ) is not { } box || sheet.Document.Model.CurrentSourceRange( element ) is null )
                    continue;
                var distance = Point.Distance( point, new( Math.Clamp( point.X, box.Left, box.Right ), Math.Clamp( point.Y, box.Top, box.Bottom ) ) );
                if ( distance >= least )
                    continue;
                nearest = new( sheet.Document, element, host, sheet.Scale );
                least = distance;
            }
        }

        return nearest;
    }

    public override void Render( DrawingContext context )
    {
        if ( TakesInk )
        {
            context.FillRectangle( Brushes.Transparent, new( Bounds.Size ) );
        }

        StrokesDrawn = 0;
        foreach ( var ( stroke, frame, scale ) in Drawn() )
        {
            InkMark.Of( stroke.Tool, new( stroke.Color, stroke.Width ), stroke.Points, scale ).Draw( context, frame );
            StrokesDrawn ++;
        }
    }

    /// <summary>Ink whose margin has become too narrow for it moves towards the text instead of off the page.</summary>
    private Rect OnPage( Rect frame, Rect extent )
    {
        var left = frame.X + Math.Min( extent.Left * frame.Width, extent.Right * frame.Width );
        var room = Bounds.Width - extent.Width * Math.Abs( frame.Width );
        return frame.Translate( new( Math.Clamp( left, Math.Min( 0, room ), Math.Max( 0, room ) ) - left, 0 ) );
    }
}
