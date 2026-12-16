namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _closingDocument = new();
    private DocumentTabController TabActions => field ??= new( new DocumentTabHost( this ) );

    internal Task DocumentTabActionTask => TabActions.DocumentTabActionTask;

    private DocumentSurfacesSession? TabSession => SessionParticipants?.Find<DocumentSurfacesSession>();

    private bool HasActiveBookTab => !PdfFocused && TabSession?.Active is not null;

    private void RegisterDocumentTabCommands()
    {
        DocumentTabCommands commands = new( () => TabSession, () => DocumentTabs.ItemCount, () => PdfFocused, UiText.Lookup );
        commands.Register( _commandRouter, TabActions.SelectAdjacentDocumentTabAsync, MoveDocumentTabAsync, CloseDocumentTabAsync, TabActions.ToggleDocumentTabPinAsync );
    }

    private void AttachDocumentTabActions() => TabActions.AttachShortcuts( this, e => _commandRouter.Shortcut( e ) );
    private void UpdateActiveDocumentTabs() => TabActions.UpdateActiveDocumentTabs();
    private void UpdateDocumentTabStates() => TabActions.UpdateDocumentTabStates();

    internal Task CloseDocumentTabAsync( DocumentLocation location ) => TabActions.CloseDocumentTabAsync( location );
    internal Task OpenDocumentTabAsync( DocumentLocation location ) => TabActions.OpenDocumentTabAsync( location );
    internal Task MoveDocumentTabAsync( DocumentLocation location, int direction ) => TabActions.MoveDocumentTabAsync( location, direction );
    internal Task ReorderDocumentTabAsync( DocumentLocation location, int position, bool relative = false ) =>
        TabActions.ReorderDocumentTabAsync( location, position, relative );

    private sealed class DocumentTabHost( StudioWindow window ) : IDocumentTabHost
    {
        public TabControl Tabs => window.DocumentTabs;
        public EditingSession Session => window.Session;
        public DocumentSurfacesSession? TabSession => window.TabSession;
        public EventWork Events => window.Events;
        public SuppressionScope Closing => window._closingDocument;
        public SuppressionScope Rendering => window._rendering;
        public bool Closed => window._closed;
        public bool FileWriteInProgress => window.FileWriteInProgress;
        public string PinLabel => DocumentSurfacesText.PinTab;

        public void UpdateBookTabs() => window.UpdateBookTabs();
        public void UpdateBookTabStates() => window.UpdateBookTabStates();
        public void ActivateBookSource( BookSide side, string path ) => window.ActivateBookSource( side, path );
        public Task RefreshAfterStructureChangeAsync() => window.RefreshAfterStructureChangeAsync();
        public Task RefreshAfterDraftEditAsync() => window.RefreshAfterDraftEditAsync();
        public Task SaveLiveAsync() => window.SaveLiveAsync();
        public void StopLiveProofing() => window.StopLiveProofing();
        public Task ExecuteAsync( string id ) => window.ExecuteAsync( id );
        public void RestoreDocumentFocus() => window._focusRestoredDocument = true;
        public void ShowStatus( string message ) => window.GlobalStatus.Text = message;
        public void ReportFailure( Exception failure, string message ) => window.ShowOperationFailure( failure, ShellText.Document, message );

        public void PrepareMove()
        {
            window.CaptureWorkspaceReading();
            window.CancelSynchronization();
        }

        public void CancelSourceInput()
        {
            window.CancelSourceWork();
            window.ActiveSourceCompletion?.Close();
        }

        public async Task<ConfirmationChoice?> ConfirmCloseAsync( SourceBuffer buffer, DocumentLocation location )
        {
            var snapshot = window.Selections.CaptureSource( buffer );
            var choice = await window.Choices.CloseDocumentAsync( window, location );
            return window.Selections.IsLive( snapshot ) && snapshot.DraftUnchanged ? choice : null;
        }
    }
}
