using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The second view of the split document while it is shown.</summary>
    internal NativeCodeEditor? SecondDocumentView => SplitPresenter.SecondDocumentView;

    private DocumentPaneCommands PaneCommands => field ??= new( () => _closed ? null : TabSession, () => PdfFocused, CaptureWorkspaceReading,
        CloseFloatingDocumentWindow, ActivateBookSource, RefreshAfterStructureChangeAsync, message => GlobalStatus.Text = message );

    private void RegisterDocumentPaneCommands()
    {
        PaneCommands.Register( _commandRouter );
        Closed += ( _, _ ) => CloseFloatingDocumentWindow();
    }

    private DocumentSplitPresenter SplitPresenter => field ??= new( new SplitHost( this ) );

    private NativeCodeEditor SecondCodeView( SourceBuffer buffer, Action<Action> releaseWith )
    {
        return SecondaryCodeView.Create( Session, buffer, DocumentSplitPresenter.Identity( buffer ), () => _rendering.Suppressed, Configure, releaseWith );

        void Configure( NativeCodeEditor view, SourceGrammar syntax )
        {
            ApplySourceTheme( view, syntax );
            ApplyCodeGuides( view );
            DraftHistory.Attach( view, buffer, EditorView.Code );
        }
    }

    private sealed class SplitHost( StudioWindow window ) : IDocumentSplitHost
    {
        public EditingSession Session => window.Session;
        public DocumentViews Views => window.Views;
        public Button CloseButton() => window.IconCommand( DocumentPaneCommands.Close, DocumentSurfacesText.CloseSecondView, "close" );
        public NativeCodeEditor CreateCodeView( SourceBuffer buffer, Action<Action> releaseWith ) => window.SecondCodeView( buffer, releaseWith );
        public DesignTextRenderer RendererFor( BookSide side ) => window.NewDesignRenderer( side, window._runtime.Reading.Current.ApplyTo( window.State.PresentationFor( side ) ), null );
        public void Refresh() => window.Events.Start( window.RefreshAfterStructureChangeAsync );
    }
}
