using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Vipl.BookProof.Core;
using Vipl.BookProof.TextComparison;
using Vipl.BookProof.UI.Themes;
using InkMode = Vipl.BookProof.DocumentSurfaces.DesignInkController.InkMode;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

/// <summary>A window with one Design page and the ink tools, without the editor around them (#439).</summary>
internal sealed class InkPage : IDisposable
{
    public const string Path = "a.xhtml";

    public Window Window { get; }

    public EditingSession Session { get; }

    public SourceBuffer Buffer { get; }

    public RenderedDesignDocument Document { get; }

    public DocumentFlowPanel Flow { get; }

    public DocumentFlowRenderer Pages { get; }

    public ScrollViewer Scroll { get; }

    public DesignInkController Tools { get; }

    public InkBrushes Brushes { get; set; } = new();

    public List<string> Reports { get; } = [];

    public InkPage( string body, EditingSession? session = null, double width = 640, double zoom = 1, Comparison? comparison = null )
    {
        Session = session ?? new();
        Window = new()
        {
            Width = width,
            Height = 480,
            Styles =
            {
                new FluentTheme(), new StudioPalette(), new StudioMetrics(), new DocumentSurfacesModule().CreateStyles()
            }
        };
        Buffer = new( BookSide.Revision, Path, Source( body ), false );
        Document = new( Buffer, null );
        Tools = new( () => Session, () => Brushes, Settle, Reports.Add );
        DocumentPresentation presentation = new();
        DesignTextRenderer renderer = new( Window, BookSide.Revision, false, comparison, presentation, Session.Workspace );
        Flow = DocumentFlowRenderer.CreatePanel( Session.Workspace, null, presentation, renderer );
        Pages = new( Flow, renderer, new( exception => throw new InvalidOperationException( "The page failed.", exception ) ) );
        Tools.Attach( Flow.InkLayer );
        Tools.Show( Flow.InkLayer, Document, renderer.TextScale( zoom ) );
        Pages.Append( Document, zoom, false );
        Window.Content = Scroll = Pages.CreateScrollViewer();
        Window.Show();
        Settle();
    }

    private static string Source( string body ) => $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>Ink</title></head><body>{body}</body></html>";

    public void Take( InkMode mode )
    {
        if ( Tools.ActiveInkMode != mode )
        {
            _ = Tools.ToggleInkMode( mode );
        }
    }

    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Window.UpdateLayout();
        Window.CaptureRenderedFrame();
        Dispatcher.UIThread.RunJobs();
    }

    public DesignTextBlock Block( int index ) => ( DesignTextBlock ) EditableDesignParagraph.DisplayOf( Document.Blocks[ index ] )!;

    /// <summary>The box of a control in the window.</summary>
    public Rect BoxOf( Control control ) => new( control.TranslatePoint( default, Window )!.Value, control.Bounds.Size );

    /// <summary>The box of some words in the window, which stand on one line.</summary>
    public Rect BoxOf( string words )
    {
        var ( text, start ) = Enumerable.Range( 0, Document.Blocks.Count )
            .Select( index => ( Text: Block( index ), Start: Document.Model.Blocks[ index ].TextContent.IndexOf( words, StringComparison.Ordinal ) ) )
            .Single( found => found.Start >= 0 );
        var box = text.TextLayout.HitTestTextRange( DesignTextSelection.DisplayOffset( text, start ), words.Length ).Single();
        return box.Translate( text.TranslatePoint( new( text.Padding.Left, text.Padding.Top ), Window )!.Value );
    }

    /// <summary>The boxes around the lines of the strokes that the page shows, in the window and in the order they were drawn.</summary>
    public Rect[] Ink()
    {
        Settle();
        var layer = Flow.InkLayer;
        return [ .. layer.Drawn().Select( ink => new Rect( InWindow( ink, ink.Stroke.Points.Min( point => point.X ), ink.Stroke.Points.Min( point => point.Y ) ),
            InWindow( ink, ink.Stroke.Points.Max( point => point.X ), ink.Stroke.Points.Max( point => point.Y ) ) ) ) ];

        Point InWindow( DrawnInk ink, double x, double y ) => layer.TranslatePoint( new( ink.Frame.X + x * ink.Frame.Width, ink.Frame.Y + y * ink.Frame.Height ), Window )!.Value;
    }

    /// <summary>Drags the mouse over the points of the window with its button pressed.</summary>
    public void Drag( params Point[] points )
    {
        Window.MouseDown( points[ 0 ], MouseButton.Left );
        foreach ( var point in points[ 1 .. ] )
        {
            Window.MouseMove( point, RawInputModifiers.LeftMouseButton );
        }

        Window.MouseUp( points[ ^ 1 ], MouseButton.Left );
        Settle();
    }

    /// <summary>
    /// What a tablet reports of a pen, which the headless platform cannot simulate itself: each point of the window with the pressure there. The window is drawn
    /// after every report, as on a screen.
    /// </summary>
    public void DrawWithPen( RawInputModifiers end, params ( Point At, float Pressure )[] points )
    {
        Pointer pen = new( Pointer.GetNextFreeId(), PointerType.Pen, true );
        var layer = Flow.InkLayer;
        layer.RaiseEvent( new PointerPressedEventArgs( layer, pen, Window, points[ 0 ].At, 0, Properties( points[ 0 ].Pressure, PointerUpdateKind.LeftButtonPressed ), KeyModifiers.None ) );
        Settle();
        foreach ( var ( at, pressure ) in points[ 1 .. ] )
        {
            layer.RaiseEvent( new PointerEventArgs( InputElement.PointerMovedEvent, layer, pen, Window, at, 0, Properties( pressure, PointerUpdateKind.Other ), KeyModifiers.None ) );
            Settle();
        }

        layer.RaiseEvent( new PointerReleasedEventArgs( layer,
            pen,
            Window,
            points[ ^ 1 ].At,
            0,
            Properties( points[ ^ 1 ].Pressure, PointerUpdateKind.LeftButtonReleased ),
            KeyModifiers.None,
            MouseButton.Left ) );
        Settle();
        return;

        PointerPointProperties Properties( float pressure, PointerUpdateKind kind ) =>
            new( end | ( kind == PointerUpdateKind.LeftButtonReleased ? RawInputModifiers.None : RawInputModifiers.LeftMouseButton ), kind, 0, pressure, 0, 0 );
    }

    /// <summary>Types over the text of a paragraph, as its editor does.</summary>
    public void Type( int index, string text )
    {
        Document.Model.ReplaceEditingText( Document.Model.Blocks[ index ], text );
        Buffer.Update( Document.Model.Source, false );
        Document.AcceptRevision();
        Flow.InkLayer.InvalidateVisual();
        Settle();
    }

    public void Dispose()
    {
        Window.Close();
        Document.Dispose();
    }
}
