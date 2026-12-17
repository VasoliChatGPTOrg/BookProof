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
        UpdateActiveDocumentTabs();
    }

    private void ToggleSplitScrolling()
    {
        if ( SplitScrollingUnavailable() is { } unavailable )
        {
            GlobalStatus.Text = unavailable;
            return;
        }
        State.SplitScrollLinks[ State.ActiveSide ] = !State.IsSplitScrollLinked( State.ActiveSide );
        AlignmentMenu.Refresh();
        GlobalStatus.Text = State.IsSplitScrollLinked( State.ActiveSide ) ? UiText.CodeAndDesignScrollingLinkedForThisSource : UiText.CodeAndDesignScrollIndependentlyForThisSource;
    }

    private string? SplitScrollingUnavailable() => PdfFocused || State.ActivePath is not { } path || !Linked.HasSplit( State.ActiveSide, path ) ? UiText.UseSplitInABookSourceToLinkIts : null;

    private sealed class LinkedHost( StudioWindow window ) : ILinkedEditorHost
    {
        public EditingSession Session => window.Session;

        public DocumentViews Views => window.Views;

        public bool Rendering => window._rendering.Suppressed;

        public SuppressionScope Restoring => window._restoringLocations;

        public bool ScrollBlocked => window._capturingWorkspaceReading.Suppressed || window._closed || window.FileWriteInProgress || window.PdfFocused ||
            !window.SelectedChangeTask.IsCompleted && window._changeNavigator?.IsRunning == true;

        public ( int Anchor, int Active ) Capture( TextEditor editor )
        {
            var selection = SourceSelection.Capture( editor );
            return ( selection.Anchor, selection.Active );
        }

        public void Restore( TextEditor editor, int anchor, int active ) => new SourceSelection( anchor, active ).Restore( editor );

        public void Reveal( TextEditor editor ) => window.CodeView.Tools.GetValueOrDefault( editor )?.Features.Reveal( editor.SelectionStart, editor.SelectionLength );

        public void Layout() => window.UpdateLayout();

        public void RefreshSelection()
        {
            window.UpdateStyleInspector();
            window.UpdateDocumentStatus();
        }

        public void Moved( BookSide side, bool code )
        {
            if ( code )
            {
                window.Positions.SuppressCaretViewportReads( side );
            }
            window.NavigationChanged( side, false );
        }

        public void Store( ReadingPosition reading, EditorView renderer, bool logical ) => DocumentViewport.Store( window.State, reading, renderer, logical );
    }
}
