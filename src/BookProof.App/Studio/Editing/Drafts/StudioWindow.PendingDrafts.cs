using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterDraftActions()
    {
        DraftCommands drafts = new( () => _closed ? null : WorkspaceSession, _fileWrites, () => _analysis.Validation, FileRules,
            _ => ActiveDraftBuffer, ContentEditingUnavailable, UiText.Lookup );
        PendingDraftActions pending = new( new PendingDraftHost( this ) );
        drafts.Register( _commandRouter, new( pending.ReviewAsync, pending.ApplySelectedAsync, pending.ApplyAllAsync, RefreshAfterStructureChangeAsync, UndoOrRedoAsync ) );
    }

    private sealed class PendingDraftHost( StudioWindow window ) : FeatureHost( window ), IPendingDraftHost
    {
        public Task<PendingDraftChoice?> PendingDraftsAsync( PendingChanges changes, string? activePath ) => Window.Dialogs.PendingDraftsAsync( Window, changes, activePath );

        public async Task OpenDraftAsync( SourceBuffer draft )
        {
            if ( draft.Diagnostic is { } diagnostic )
            {
                await Window.Navigator.OpenAsync( new SourceDiagnosticRow( draft, draft.Draft, diagnostic, draft.Modified ) );
                return;
            }

            ActivateBookSource( BookSide.Revision, draft.Path );
            await Window.SetActiveEditorAsync( EditorView.Code );
            await Window.OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, draft.Path ) );
        }
    }
}
