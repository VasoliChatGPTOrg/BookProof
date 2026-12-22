namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _closingDocument = new();

    private DocumentTabController TabActions => field ??= new( new DocumentTabHost( this ) );

    private DocumentSurfacesSession? TabSession => SessionParticipants?.Find<DocumentSurfacesSession>();

    private void RegisterDocumentTabCommands()
    {
        DocumentTabCommands commands = new( () => TabSession, () => DocumentTabs.ItemCount, () => PdfFocused, UiText.Lookup );
        commands.Register( _commandRouter, TabActions.SelectAdjacentDocumentTabAsync, MoveDocumentTabAsync, CloseDocumentTabAsync, TabActions.ToggleDocumentTabPinAsync );
    }

    private void AttachDocumentTabActions() => TabActions.Attach( this, e => _commandRouter.Shortcut( e ) );

    private void UpdateActiveDocumentTabs() => TabActions.UpdateActiveDocumentTabs();

    private void UpdateDocumentTabStates() => TabActions.UpdateDocumentTabStates();

    internal Task CloseDocumentTabAsync( DocumentLocation location ) => TabActions.CloseDocumentTabAsync( location );

    internal Task OpenDocumentTabAsync( DocumentLocation location ) => TabActions.OpenDocumentTabAsync( location );

    internal Task MoveDocumentTabAsync( DocumentLocation location, int direction ) => TabActions.MoveDocumentTabAsync( location, direction );

    internal Task ReorderDocumentTabAsync( DocumentLocation location, int position, bool relative = false ) =>
        TabActions.ReorderDocumentTabAsync( location, position, relative );

    private sealed class DocumentTabHost( StudioWindow window ) : FeatureHost( window ), IDocumentTabHost
    {
        public TabControl Tabs => Window.DocumentTabs;

        public DocumentSurfacesSession? TabSession => Window.TabSession;

        public SuppressionScope Closing => Window._closingDocument;

        SuppressionScope IDocumentTabHost.Rendering => Window._rendering;

        public bool FileWriteInProgress => Window.FileWriteInProgress;

        public string PinLabel => DocumentSurfacesText.PinTab;

        public void UpdateBookTabs() => Window.UpdateBookTabs();

        public void UpdateBookTabStates() => Window.UpdateBookTabStates();

        public Task RefreshAfterStructureChangeAsync() => Window.RefreshAfterStructureChangeAsync();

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
