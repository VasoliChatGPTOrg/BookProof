namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _closingDocument = new();

    private DocumentTabController TabActions => field ??= new( new DocumentTabHost( this ) );

    private DocumentSurfacesSession? TabSession => SessionParticipants?.Find<DocumentSurfacesSession>();

    private bool BooksOnly => State.Mode == WorkMode.Compare || ActiveWorkspace.Kind is not ( WorkspaceKind.Edit or WorkspaceKind.Structure or WorkspaceKind.Styles );

    private void RegisterDocumentTabCommands()
    {
        DocumentTabCommands commands = new( () => TabSession, () => DocumentTabs.ItemCount, () => PdfFocused || BooksOnly, UiText.Lookup )
        {
            BookDismissal = ActiveBookDismissal
        };
        commands.Register( _commandRouter, TabActions.SelectAdjacentDocumentTabAsync, MoveDocumentTabAsync, CloseDocumentTabAsync, TabActions.ToggleDocumentTabPinAsync );
    }

    private void AttachDocumentTabActions()
    {
        Describe( BookTabs, UiText.Book );
        Describe( _document.Documents, UiText.Documents );
        TabActions.Attach( this, e => _commandRouter.Shortcut( e ) );
    }

    internal Task CloseDocumentTabAsync( DocumentLocation location ) => TabActions.CloseDocumentTabAsync( location );

    internal Task OpenDocumentTabAsync( DocumentLocation location ) => TabActions.OpenDocumentTabAsync( location );

    internal Task MoveDocumentTabAsync( DocumentLocation location, int direction ) => TabActions.MoveDocumentTabAsync( location, direction );

    internal Task ReorderDocumentTabAsync( DocumentLocation location, int position, bool relative = false ) =>
        TabActions.ReorderDocumentTabAsync( location, position, relative );

    private sealed class DocumentTabHost( StudioWindow window ) : FeatureHost( window ), IDocumentTabHost
    {
        public bool BooksOnly => Window.BooksOnly;

        public TabControl Books => Window.BookTabs;

        public TabControl Files => Window._document.Documents;

        public DocumentSurfacesSession? TabSession => Window.TabSession;

        public SuppressionScope Closing => Window._closingDocument;

        SuppressionScope IDocumentTabHost.Rendering => Window._rendering;

        public void UpdateBookTabs() => Window.UpdateBookTabs();

        public void UpdateBookTabStates() => Window.UpdateBookTabStates();

        public Task SaveLiveAsync() => Window.SaveLiveAsync();

        public void StopLiveProofing() => Window.StopLiveProofing();

        public void RestoreDocumentFocus() => Window.Positions.FocusDocument = true;

        public void ReportFailure( Exception failure, string message ) => Window.ShowOperationFailure( failure, ShellText.Document, message );

        public void PrepareMove()
        {
            Window.CaptureWorkspaceReading();
            Window.CancelSynchronization();
        }

        public void CancelSourceInput()
        {
            Window.CancelSourceWork();
            Window.ActiveSourceCompletion?.Close();
        }

        public async Task<ConfirmationChoice?> ConfirmCloseAsync( SourceBuffer buffer, DocumentLocation location )
        {
            var snapshot = Window.Selections.CaptureSource( buffer );
            var choice = await Window.Choices.CloseDocumentAsync( Window, location );
            return Window.Selections.IsLive( snapshot ) && snapshot.DraftUnchanged ? choice : null;
        }
    }
}
