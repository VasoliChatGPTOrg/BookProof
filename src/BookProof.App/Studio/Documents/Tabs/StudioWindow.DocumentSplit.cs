using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The second view of the split document while it is shown.</summary>
    internal NativeCodeEditor? SecondDocumentView => SplitPresenter.SecondCodeView;

    private DocumentPaneCommands PaneCommands => field ??= new( () => _closed ? null : TabSession, () => PdfFocused, CaptureWorkspaceReading,
        FloatingDocument.Close, ActivateReturnedDocument, RefreshAfterDraftEditAsync, message => GlobalStatus.Text = message );

    private void RegisterDocumentPaneCommands()
    {
        PaneCommands.Register( _commandRouter );
        Closed += ( _, _ ) => FloatingDocument.Close();
    }

    /// <summary>The document whose own view was closed goes on in the pane, with the keyboard at its caret (#623).</summary>
    private void ActivateReturnedDocument( BookSide side, string path )
    {
        ActivateBookSource( side, path );
        Positions.FocusDocument = true;
    }

    private DocumentSplitPresenter SplitPresenter => field ??= new( new SplitHost( this ) );

    private NativeCodeEditor SecondCodeView( SourceBuffer buffer, Action<Action> releaseWith )
    {
        return SecondaryCodeView.Create( Session, buffer, DocumentSplitPresenter.Identity( buffer ), () => _rendering.Suppressed, Configure, releaseWith );

        void Configure( NativeCodeEditor view, SourceGrammar syntax )
        {
            SourceEditorTheme.Attach( this, view, syntax, releaseWith );
            ApplyCodeGuides( view );
            DraftHistory.Attach( view, buffer, null );
        }
    }

    private sealed class SplitHost( StudioWindow window ) : FeatureHost( window ), IDocumentSplitHost
    {
        public Button CloseButton() => Window.IconCommand( DocumentPaneCommands.Close, DocumentSurfacesText.CloseSecondView, "close" );

        public NativeCodeEditor CreateCodeView( SourceBuffer buffer, Action<Action> releaseWith )
        {
            var view = Window.SecondCodeView( buffer, releaseWith );
            // The view takes the commands with the keyboard, so nothing is left to activate.
            releaseWith( Window.Shortcuts.AttachSource( view, () =>
            {
            } ).Dispose );
            return view;
        }

        public ( ScrollViewer Design, IDisposable? Viewport ) DrawDesign( RenderedDesignDocument document ) => Window.DesignView.RenderForReading( document );

        public void FocusDocument() => Window.Positions.FocusDocument = true;

        public void Refresh() => Window.Events.Start( Window.RefreshAfterStructureChangeAsync );
    }
}
