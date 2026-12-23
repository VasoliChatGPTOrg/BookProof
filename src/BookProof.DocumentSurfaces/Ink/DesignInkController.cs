using Avalonia.VisualTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Keeps the active tool of the reader's ink and turns what is drawn on the open pages into strokes of the project (#439).</summary>
public sealed class DesignInkController
{
    /// <summary>What a contact on a Design page does while ink is on: draw with a brush, or erase whole strokes.</summary>
    public enum InkMode
    {
        Pen, Pencil, Marker, Eraser
    }

    /// <summary>The digits kept of a point, which is a fraction of its block; the last one is far below a pixel.</summary>
    private const int PointDigits = 5;

    private readonly Func<EditingSession> _session;
    private readonly Func<InkBrushes> _brushes;
    private readonly Action _modeChanged;
    private readonly Action<string> _report;
    private readonly List<InkLayer> _pages = [];
    private readonly InkContacts _contacts;

    public DesignInkController( Func<EditingSession> session, Func<InkBrushes> brushes, Action modeChanged, Action<string> report )
    {
        ( _session, _brushes, _modeChanged, _report ) = ( session, brushes, modeChanged, report );
        _contacts = new( this );
    }

    /// <summary>The active ink mode; null while the pointer selects text as usual.</summary>
    public InkMode? ActiveInkMode { get; private set; }

    /// <summary>The drawing tool in use, or the one used last. The fields of the brush show and change this one's.</summary>
    public InkTool DrawingTool { get; private set; }

    /// <summary>Turns a mode on, or off when it is already on; while a mode is on the pointer draws or erases and selects nothing.</summary>
    public Task ToggleInkMode( InkMode mode )
    {
        ActiveInkMode = ActiveInkMode == mode ? null : mode;
        DrawingTool = ToolOf( ActiveInkMode ) ?? DrawingTool;
        _contacts.Reset();
        foreach ( var page in _pages )
        {
            Offer( page );
        }

        _modeChanged();
        _report( ActiveInkMode switch
        {
            null => DocumentSurfacesText.InkModeOff,
            InkMode.Eraser => DocumentSurfacesText.InkEraserOn,
            _ => DocumentSurfacesText.InkDrawingOn
        } );
        return Task.CompletedTask;
    }

    /// <summary>Follows a page while it is open.</summary>
    public void Attach( InkLayer page )
    {
        _contacts.Attach( page );
        page.AttachedToVisualTree += ( _, _ ) =>
        {
            _pages.Add( page );
            Offer( page );
        };
        page.DetachedFromVisualTree += ( _, _ ) => _pages.Remove( page );
    }

    /// <summary>Shows the ink of a document on a page, in the zoom of its text.</summary>
    public void Show( InkLayer page, RenderedDesignDocument document, double scale ) => page.Show( document, scale, () => document.Ink( _session() ) );

    /// <summary>Lets a page take ink or leave the pointer to its text. A paragraph that is open for typing closes, because it could no longer be reached.</summary>
    private void Offer( InkLayer page )
    {
        page.TakesInk = ActiveInkMode is not null;
        if ( page.TakesInk && TopLevel.GetTopLevel( page )?.FocusManager.GetFocusedElement() is DesignParagraphTextBox typing && page.GetVisualParent()?.IsVisualAncestorOf( typing ) == true )
        {
            page.Focus();
        }
    }

    /// <summary>The brush of a drawing mode with its tool, or null for the eraser.</summary>
    internal ( InkTool Tool, InkBrush Brush )? BrushOf( InkMode mode ) => ToolOf( mode ) is { } tool ? ( tool, _brushes().For( tool ) ) : null;

    private static InkTool? ToolOf( InkMode? mode ) => mode switch
    {
        InkMode.Pen => InkTool.Pen,
        InkMode.Pencil => InkTool.Pencil,
        InkMode.Marker => InkTool.Marker,
        _ => null
    };

    /// <summary>Ends a contact with a page: what a brush has drawn becomes one stroke, and an eraser that found nothing says so.</summary>
    internal void Finish( InkLayer page, InkMode mode, IReadOnlyList<InkPoint> samples, bool erased )
    {
        if ( BrushOf( mode ) is var ( tool, brush ) )
        {
            _report( Draw( page, tool, brush, samples ) ? DocumentSurfacesText.InkStrokeDrawn : DocumentSurfacesText.InkNeedsText );
        }
        else if ( !erased )
        {
            _report( DocumentSurfacesText.InkNothingToErase );
        }
    }

    /// <summary>Adds a stroke, given in the coordinates of the page, to the block or picture nearest to its middle, as one Undo step.</summary>
    private bool Draw( InkLayer page, InkTool tool, InkBrush brush, IReadOnlyList<InkPoint> samples )
    {
        var middle = PlacedInk.Around( samples ).Center;
        if ( page.Nearest( middle ) is not { Document: { IsOpen: true, Model: var model, Buffer: var buffer } } target || model.CurrentSourceRange( target.Element ) is not { } range ||
             InkPlacement.Shown( target.Host ) is not { } shown || InkPlacement.BoxOn( page, target.Host, null ) is not { } box || page.TranslatePoint( middle, shown ) is not { } inside )
            return false;

        var session = _session();
        var stroke = ReadingInk.Create( tool,
            brush.Color,
            brush.Width,
            buffer.Side,
            buffer.Path,
            model.CurrentSource,
            range.Start,
            range.End,
            [ .. samples.Select( InBox ) ],
            session.BookFor( buffer.Side )?.Name,
            InkPlacement.PlaceIn( shown, inside ) );
        Change( session, session.Workspace.Ink.Add( stroke ) );
        return true;

        InkPoint InBox( InkPoint sample ) => new( Math.Round( ( sample.X - box.X ) / box.Width, PointDigits ),
            Math.Round( ( sample.Y - box.Y ) / box.Height, PointDigits ),
            Math.Round( sample.Pressure, PointDigits ) );
    }

    /// <summary>Erases what an eraser touches on its way over a page, every stroke as one Undo step.</summary>
    internal bool Erase( InkLayer page, Point from, Point to, double reach )
    {
        var touched = InkEraser.Touched( page.Drawn(), from, to, reach );
        foreach ( var stroke in touched )
        {
            var session = _session();
            Change( session, ReadingInk.Erase( session.Workspace.Ink, stroke.Id ) );
            _report( DocumentSurfacesText.InkStrokeErased );
        }

        return touched.Length > 0;
    }

    private void Change( EditingSession session, ImmutableArray<InkStroke> ink )
    {
        session.ChangeInk( session.Workspace.Ink, ink );
        foreach ( var page in _pages )
        {
            page.InvalidateVisual();
        }
    }
}
