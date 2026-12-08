using Vipl.BookProof.App.Workspace;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

/// <summary>
/// A document floated into its own window (#579), owned by the workspace. The window shows a view of the document's one draft and
/// history, as the second view of a split does (#583); the document pane shows that the document is in its own window. Closing the
/// window or Redock returns the document to the pane. The window's bounds are saved with the workspace and kept within the
/// current monitors' work areas; on single-view platforms the window is an in-app panel.
/// </summary>
public sealed partial class StudioWindow
{
    private const string RedockCommand = "redock-document";

    /// <summary>The floating document's window while it is open.</summary>
    internal Window? FloatingDocumentWindow { get; private set; }

    /// <summary>The floating window's view of the draft.</summary>
    internal NativeCodeEditor? FloatingDocumentView { get; private set; }

    private void RegisterFloatingDocumentCommands()
    {
        _commandRouter.Register( "float-document", FloatActiveDocumentAsync, () => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToFloat );
        _commandRouter.Register( RedockCommand, RedockDocumentAsync, () => State.FloatingDocument is null ? UiText.NoDocumentIsFloating : null );
        Closed += ( _, _ ) => CloseFloatingDocumentWindow();
    }

    private async Task FloatActiveDocumentAsync()
    {
        CaptureWorkspaceReading();
        var location = new DocumentLocation( State.ActiveSide, State.ActivePath! );
        if ( State.DocumentSplit is { } split && split.Side == location.Side && split.Path == location.Path )
        {
            State.DocumentSplit = null;
        }

        State.FloatingDocument = new( location.Side, location.Path );
        Session.Touch();
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.DocumentFloated, Path.GetFileName( location.Path ) );
    }

    private async Task RedockDocumentAsync()
    {
        if ( State.FloatingDocument is not { } floating )
            return;
        CloseFloatingDocumentWindow();
        State.FloatingDocument = null;
        Session.Touch();
        ActivateBookSource( floating.Side, floating.Path );
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.DocumentRedocked, Path.GetFileName( floating.Path ) );
    }

    /// <summary>
    /// The document pane's content: a note with Redock when its document floats, which also opens or brings forward that window,
    /// otherwise the document's views, which are built only then so the floating document has no view in the pane.
    /// </summary>
    private Control WithFloatingDocument( SourceBuffer[] buffers, Func<Control> views )
    {
        if ( State.Mode != WorkMode.Edit || buffers is not [ var buffer ] || State.FloatingDocument is not { } floating
            || floating.Side != buffer.Side || floating.Path != buffer.Path )
        {
            if ( State.FloatingDocument is null )
            {
                CloseFloatingDocumentWindow();
            }

            return WithDocumentSplit( views(), buffers );
        }

        ShowFloatingDocumentWindow( buffer );
        return SourcePlaceholder( UiText.Format( UiText.DocumentShownInItsOwnWindow, Path.GetFileName( buffer.Path ) ), Cmd( RedockCommand, UiText.RedockDocument, "document" ) );
    }

    private void ShowFloatingDocumentWindow( SourceBuffer buffer )
    {
        if ( FloatingDocumentWindow is { } open && open.Tag is DocumentLocation shown && shown.Side == buffer.Side && shown.Path == buffer.Path )
        {
            open.Activate();
            return;
        }

        CloseFloatingDocumentWindow();
        List<Action> release = [];
        var view = SecondCodeView( buffer, release.Add );
        var header = Row( Glyph( "document" ), Text( buffer.Path, "strong" ), IconCommand( RedockCommand, UiText.RedockDocument, "dock" ) );
        var chrome = new Border
        {
            Child = header,
            Classes = { "studio-source", "studio-floating-tool-header" }
        };
        var panel = new DockPanel();
        DockPanel.SetDock( chrome, Dock.Top );
        panel.Children.Add( chrome );
        panel.Children.Add( view );
        var window = new Window
        {
            Title = UiText.Format( UiText.BookProof, buffer.Path ),
            ShowInTaskbar = false,
            Tag = new DocumentLocation( buffer.Side, buffer.Path ),
            Content = panel,
            Classes = { "studio", "studio-floating-document-window" }
        };
        FloatingWindowPlacement.Place( window, this, State.FloatingDocument?.Bounds, FloatingWindowPlacement.WorkAreas( this ) );
        window.Closing += ( _, _ ) =>
        {
            if ( ReferenceEquals( FloatingDocumentWindow, window ) )
            {
                CaptureFloatingDocumentBounds();
            }
        };
        window.Closed += ( _, _ ) =>
        {
            foreach ( var step in release )
            {
                step();
            }

            if ( !ReferenceEquals( FloatingDocumentWindow, window ) )
                return;
            FloatingDocumentWindow = null;
            FloatingDocumentView = null;
            // Closing the window returns the document to the pane rather than closing it.
            Events.Start( RedockDocumentAsync );
        };
        FloatingDocumentWindow = window;
        FloatingDocumentView = view;
        window.Show( this );
    }

    private void CloseFloatingDocumentWindow()
    {
        if ( FloatingDocumentWindow is not { } window )
            return;
        FloatingDocumentWindow = null;
        FloatingDocumentView = null;
        window.Close();
    }

    /// <summary>Records where the floating window stands, as the workspace is captured for saving and as the window closes.</summary>
    private void CaptureFloatingDocumentBounds()
    {
        if ( FloatingDocumentWindow is not { } window || State.FloatingDocument is not { } floating )
            return;
        State.FloatingDocument = floating with
        {
            Bounds = FloatingWindowPlacement.Capture( window )
        };
    }
}
