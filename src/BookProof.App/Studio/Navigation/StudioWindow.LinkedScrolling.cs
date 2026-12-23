using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private LinkedEditors Linked => field ??= new( new LinkedHost( this ) );

    private void ActivateRenderedSubview( BookSide side, string path, EditorView renderer )
    {
        var view = State.ViewFor( side, path );
        view.ActiveSubview = renderer;
        if ( _rendering.Suppressed || _restoringLocations.Suppressed )
            return;
        Positions.EndReveal( side );
        view.Editor = Linked.HasSplit( side, path ) ? EditorView.Split : renderer;
        ActivateBookSource( side, path );
        TabActions.UpdateActiveDocumentTabs();
    }

    private sealed class LinkedHost( StudioWindow window ) : FeatureHost( window ), ILinkedEditorHost
    {
        public bool ScrollBlocked => Window._capturingWorkspaceReading.Suppressed || Window._closed || Window.FileWriteInProgress || Window.PdfFocused ||
            !Window.SelectedChangeTask.IsCompleted && Window.ChangeNavigation.IsRunning;

        public ( int Anchor, int Active ) Capture( TextEditor editor )
        {
            var selection = SourceSelection.Capture( editor );
            return ( selection.Anchor, selection.Active );
        }

        public void Restore( TextEditor editor, int anchor, int active ) => new SourceSelection( anchor, active ).Restore( editor );

        public void Reveal( TextEditor editor ) => Window.CodeView.Tools.GetValueOrDefault( editor )?.Features.Reveal( editor.SelectionStart, editor.SelectionLength );

        public void RefreshSelection()
        {
            Window.UpdateStyleInspector();
            Window.UpdateDocumentStatus();
        }

        public void FollowCaret( SourceBuffer buffer, int offset )
        {
            Window.StyleInspector.SelectCodeParagraph( buffer, offset );
            Window.UpdateDocumentStatus();
        }

        public void Moved( BookSide side, bool code )
        {
            if ( code )
            {
                Window.Positions.SuppressCaretViewportReads( side );
            }
            Window.NavigationChanged( side, false );
        }

        public void ScrollLinkChanged() => Window.AlignmentMenu.Refresh();

        public void Store( ReadingPosition reading, EditorView renderer, bool logical ) => DocumentViewport.Store( Window.State, reading, renderer, logical );
    }
}
