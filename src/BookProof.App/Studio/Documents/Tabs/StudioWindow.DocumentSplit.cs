using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CloseSplitCommand = "close-document-split";

    /// <summary>The second view of the split document while it is shown.</summary>
    internal NativeCodeEditor? SecondDocumentView => SplitPresenter.SecondDocumentView;

    private void RegisterDocumentSplitCommands()
    {
        _commandRouter.Register( [ "split-document-right", "split-document-down" ],
            id => SplitActiveDocumentAsync( id == "split-document-right" ? DocumentSplitOrientation.Right : DocumentSplitOrientation.Down ),
            _ => HasActiveBookTab ? null : DocumentSurfacesText.SelectAnOpenBookDocumentToSplit );
        _commandRouter.Register( CloseSplitCommand, CloseDocumentSplitAsync, () => ActiveSplit is null ? DocumentSurfacesText.NoDocumentIsSplit : null );
    }

    /// <summary>The split of the active document, or null when it is not split.</summary>
    private DocumentSplitView? ActiveSplit => State.ActivePath is { } path ? State.SplitOf( State.ActiveSide, path ) : null;

    private async Task SplitActiveDocumentAsync( DocumentSplitOrientation orientation )
    {
        CaptureWorkspaceReading();
        State.Split( State.ActiveSide, State.ActivePath!, orientation );
        Session.Touch();
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( DocumentSurfacesText.DocumentSplitShown, Path.GetFileName( State.ActivePath! ) );
    }

    private async Task CloseDocumentSplitAsync()
    {
        CaptureWorkspaceReading();
        State.Unsplit( State.ActiveSide, State.ActivePath! );
        Session.Touch();
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = DocumentSurfacesText.DocumentSplitClosed;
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
        public Button CloseButton() => window.IconCommand( CloseSplitCommand, DocumentSurfacesText.CloseSecondView, "close" );
        public NativeCodeEditor CreateCodeView( SourceBuffer buffer, Action<Action> releaseWith ) => window.SecondCodeView( buffer, releaseWith );
        public DesignTextRenderer RendererFor( BookSide side ) => window.NewDesignRenderer( side, window._runtime.Reading.Current.ApplyTo( window.State.PresentationFor( side ) ), null );
        public void Refresh() => window.Events.Start( window.RefreshAfterStructureChangeAsync );
    }
}
