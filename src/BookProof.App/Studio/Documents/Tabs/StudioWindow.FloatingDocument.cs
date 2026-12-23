using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private FloatingDocument FloatingDocument => field ??= new( this,
        () => State,
        () => Linked,
        SecondCodeView,
        location => Row( TabActions.RedockHandle( location, () => FloatingDocument.Window, PaneCommands.RedockAsync ),
            IconCommand( DocumentPaneCommands.Redock, DocumentSurfacesText.RedockDocument, "dock" ) ),
        () => Events.Start( PaneCommands.RedockAsync ) );

    /// <summary>The floating document's window while it is open.</summary>
    internal FloatingToolWindow? FloatingDocumentWindow => FloatingDocument.Window;

    /// <summary>The floating window's view of the draft.</summary>
    internal NativeCodeEditor? FloatingDocumentView => FloatingDocument.View;

    /// <summary>
    /// The document pane's content: a note with Redock while its document is in its own window, otherwise the document's views, which
    /// are built only then so the floating document has no view in the pane.
    /// </summary>
    private Control WithFloatingDocument( SourceBuffer[] buffers, Func<Control> views ) => FloatingDocument.Shows( buffers )
        ? DocumentPanes.Placeholder( UiText.Format( DocumentSurfacesText.DocumentShownInItsOwnWindow, Path.GetFileName( buffers[ 0 ].Path ) ),
            Cmd( DocumentPaneCommands.Redock, DocumentSurfacesText.RedockDocument, "document" ) )
        : SplitPresenter.Compose( views(), buffers );
}
